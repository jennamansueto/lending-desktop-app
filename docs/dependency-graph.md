# Dependency Graph — Contoso Commercial Lending Desk

Phase 1 dependency documentation for the modernization program. All edges below were traced from the actual code: form event handlers in `src/LendingDesk/Forms/*.cs`, the data access layer in `src/LendingDesk/Data/OracleDb.cs`, calculation logic in `src/LendingDesk/Core/LoanCalculator.cs`, and the database objects in `database/schema.sql` and `database/plsql/pkg_lending.sql`.

## 1. Component graph

Forms depend on two things: the pure calculation library (`Core/LoanCalculator`) and the static data-access class (`Data/OracleDb`), which is the single choke point for all Oracle traffic (raw SQL via `Query`/`Execute`, stored functions via `CalcLateFee`/`GetPayoffAmount`).

```mermaid
flowchart TB
    subgraph UI["WinForms UI (src/LendingDesk/Forms)"]
        MainForm["MainForm<br/>(launcher only)"]
        LoanApplicationForm["LoanApplicationForm<br/>eligibility rules in code-behind"]
        PricingForm["PricingForm<br/>pricing + amortization"]
        BorrowerLookupForm["BorrowerLookupForm<br/>search + duplicated prequal rules"]
        StatementsForm["StatementsForm<br/>schedule viewer / CSV / payoff"]
    end

    subgraph Core["Core (no DB dependencies)"]
        LoanCalculator["LoanCalculator<br/>PriceRate, MonthlyPayment,<br/>BuildSchedule, CalcOriginationFee"]
    end

    subgraph Data["Data access (ADO.NET)"]
        OracleDb["OracleDb<br/>Query / Execute /<br/>CalcLateFee / GetPayoffAmount"]
    end

    subgraph Oracle["Oracle database (LENDING schema)"]
        BORROWER[("BORROWER")]
        LOAN_APPLICATION[("LOAN_APPLICATION")]
        LOAN[("LOAN")]
        PAYMENT_SCHEDULE[("PAYMENT_SCHEDULE")]
        PAYMENT[("PAYMENT")]
        SEQ_LOAN_APPLICATION["SEQ_LOAN_APPLICATION<br/>(sequence)"]
        PKG_LENDING["PKG_LENDING<br/>(PL/SQL package)"]
    end

    MainForm --> LoanApplicationForm
    MainForm --> PricingForm
    MainForm --> BorrowerLookupForm
    MainForm --> StatementsForm

    LoanApplicationForm --> LoanCalculator
    PricingForm --> LoanCalculator

    LoanApplicationForm --> OracleDb
    PricingForm --> OracleDb
    BorrowerLookupForm --> OracleDb
    StatementsForm --> OracleDb

    OracleDb -->|"INSERT"| LOAN_APPLICATION
    OracleDb -->|"NEXTVAL"| SEQ_LOAN_APPLICATION
    OracleDb -->|"SELECT"| BORROWER
    OracleDb -->|"SELECT (count subquery)"| LOAN
    OracleDb -->|"SELECT"| PAYMENT_SCHEDULE
    OracleDb -->|"CALC_LATE_FEE / GET_PAYOFF_AMOUNT"| PKG_LENDING

    PKG_LENDING -->|"SELECT"| LOAN
    PKG_LENDING -->|"SELECT"| PAYMENT_SCHEDULE
    PKG_LENDING -->|"SELECT"| PAYMENT
```

Key observations:

- **`LoanCalculator` has zero database dependencies.** It is a pure static class over its inputs (product type, credit score, LTV, deposits, principal, rate, term). It is already exercised by `tools/ParityCorpusGenerator`, which captures its input→output behavior as the golden parity corpus in `parity/golden/`.
- **`OracleDb` is the only class that opens a connection.** Every SQL statement and stored-proc call in the app flows through its four public methods, so the data-access seam for migration is already narrow.
- **Business rules live in three places** (a classic legacy smell): C# code-behind (eligibility in `LoanApplicationForm`, duplicated prequal thresholds in `BorrowerLookupForm`), the `Core` library (pricing/amortization), and PL/SQL (`PKG_LENDING`: late fees, payoff quotes).

## 2. Screen-to-table matrix

Traced from the literal SQL text and stored-proc calls in each form. "Indirect" means the table is touched inside `PKG_LENDING` on the form's behalf.

| Form | BORROWER | LOAN | LOAN_APPLICATION | PAYMENT_SCHEDULE | PAYMENT | Sequences / PL/SQL |
|---|---|---|---|---|---|---|
| **MainForm** | — | — | — | — | — | — (launcher only, no SQL) |
| **LoanApplicationForm** | — | — | **WRITE** (`INSERT INTO LOAN_APPLICATION`) | — | — | `SEQ_LOAN_APPLICATION.NEXTVAL` |
| **PricingForm** | — | — | — | — | — | `PKG_LENDING.CALC_LATE_FEE` (no table access) |
| **BorrowerLookupForm** | READ (`LIKE` search) | READ (active-loan count subquery) | — | — | — | — |
| **StatementsForm** | — | READ *(indirect)* | — | READ (direct `SELECT` by `LOAN_ID`) + READ *(indirect)* | READ *(indirect)* | `PKG_LENDING.GET_PAYOFF_AMOUNT` |

Statement-level detail:

- **LoanApplicationForm** (`SaveApplication`): `INSERT INTO LOAN_APPLICATION (APP_ID, BORROWER_ID, PRODUCT_TYPE, AMOUNT, TERM_MONTHS, CREDIT_SCORE, DTI, LTV, STATUS, CREATED_AT) VALUES (SEQ_LOAN_APPLICATION.NEXTVAL, ...)` — the app's only write path.
- **BorrowerLookupForm** (`btnSearch_Click`): `SELECT ... FROM BORROWER B WHERE UPPER(B.LEGAL_NAME) LIKE :term OR B.TAX_ID LIKE :term` with a correlated subquery `(SELECT COUNT(*) FROM LOAN L WHERE L.BORROWER_ID = B.BORROWER_ID)`.
- **StatementsForm** (`btnLoad_Click`): `SELECT PERIOD_NO, DUE_DATE, PAYMENT_AMT, INTEREST_AMT, PRINCIPAL_AMT, BALANCE_AFTER FROM PAYMENT_SCHEDULE WHERE LOAN_ID = :id`; (`btnPayoff_Click`): `PKG_LENDING.GET_PAYOFF_AMOUNT(:loan_id, :as_of)`.
- **PricingForm** (`btnLateFee_Click`): `PKG_LENDING.CALC_LATE_FEE(:payment_amt, :days_late)` — a pure calculation that happens to live in the database; everything else on the screen uses `LoanCalculator` in-process.
- No form touches `SEQ_LOAN` or `SEQ_PAYMENT`; those are used only by the seed scripts (`database/seed/`), i.e. loans and payments are booked by out-of-band back-office processes, not this client.

```mermaid
flowchart LR
    LoanApplicationForm -->|"INSERT + SEQ_LOAN_APPLICATION.NEXTVAL"| LOAN_APPLICATION[("LOAN_APPLICATION")]
    BorrowerLookupForm -->|"SELECT (search)"| BORROWER[("BORROWER")]
    BorrowerLookupForm -->|"SELECT COUNT(*)"| LOAN[("LOAN")]
    StatementsForm -->|"SELECT (schedule)"| PAYMENT_SCHEDULE[("PAYMENT_SCHEDULE")]
    StatementsForm -.->|"GET_PAYOFF_AMOUNT"| PKG_LENDING["PKG_LENDING"]
    PricingForm -.->|"CALC_LATE_FEE"| PKG_LENDING
    PKG_LENDING -->|"SELECT"| LOAN
    PKG_LENDING -->|"SELECT"| PAYMENT_SCHEDULE
    PKG_LENDING -->|"SELECT"| PAYMENT[("PAYMENT")]
```

## 3. PL/SQL call graph — PKG_LENDING

`database/plsql/pkg_lending.sql` defines two stored functions. Both are read-only (no DML), which greatly simplifies migration.

```mermaid
flowchart TB
    subgraph Callers
        PricingForm["PricingForm.btnLateFee_Click"]
        StatementsForm["StatementsForm.btnPayoff_Click"]
    end

    subgraph PKG_LENDING["PKG_LENDING (package body)"]
        CALC_LATE_FEE["CALC_LATE_FEE(p_payment_amt, p_days_late)<br/>10-day grace, then 5% of payment,<br/>min $25, cap $150"]
        GET_PAYOFF_AMOUNT["GET_PAYOFF_AMOUNT(p_loan_id, p_as_of)<br/>remaining principal + accrued<br/>actual/365 interest + unpaid late fees"]
    end

    PricingForm -->|"via OracleDb.CalcLateFee"| CALC_LATE_FEE
    StatementsForm -->|"via OracleDb.GetPayoffAmount"| GET_PAYOFF_AMOUNT

    CALC_LATE_FEE -.->|"pure calculation,<br/>touches NO tables"| NOTABLES(("no table access"))

    GET_PAYOFF_AMOUNT -->|"SELECT ANNUAL_RATE, PRINCIPAL,<br/>FUNDED_DATE"| LOAN[("LOAN")]
    GET_PAYOFF_AMOUNT -->|"SELECT MIN(BALANCE_AFTER),<br/>MAX(DUE_DATE)"| PAYMENT_SCHEDULE[("PAYMENT_SCHEDULE")]
    GET_PAYOFF_AMOUNT -->|"SELECT NVL(SUM(LATE_FEE),0)"| PAYMENT[("PAYMENT")]
```

| Function | Table access | Business rule |
|---|---|---|
| `CALC_LATE_FEE` | **None** — pure computation over its arguments | ≤10 days late → $0; otherwise 5% of payment, floor $25, cap $150 (2013 servicing agreement) |
| `GET_PAYOFF_AMOUNT` | `LOAN` (rate, principal, funded date), `PAYMENT_SCHEDULE` (balance & last due date as of a date), `PAYMENT` (sum of late fees) | Payoff = remaining principal + accrued actual/365 simple interest since last due date + unpaid late fees |

Note: `CALC_LATE_FEE` is stored in the database purely by historical accident — it reads no tables and could be a client- or service-side function.

## 4. Migration cut lines

Target architecture: **data layer (Postgres) → service layer (.NET 8) → orchestration layer (Temporal) → UI layer (React)**. The graph above suggests the following decomposition:

```mermaid
flowchart TB
    subgraph UI_Layer["UI layer (React)"]
        U1["Application intake screen"]
        U2["Pricing & amortization screen"]
        U3["Borrower search screen"]
        U4["Statements / payoff screen"]
    end

    subgraph Orchestration["Orchestration layer (Temporal)"]
        O1["Application intake workflow<br/>(eligibility -> persist -> route to underwriting)"]
    end

    subgraph Services["Service layer (.NET 8)"]
        S1["Pricing & Amortization service<br/>(from Core/LoanCalculator + CALC_LATE_FEE)"]
        S2["Eligibility service<br/>(from LoanApplicationForm + BorrowerLookupForm rules, deduplicated)"]
        S3["Servicing service<br/>(schedules, payoff — from StatementsForm + GET_PAYOFF_AMOUNT)"]
        S4["Borrower service<br/>(search, relationship data)"]
    end

    subgraph DataLayer["Data layer (Postgres)"]
        D[("borrower, loan_application, loan,<br/>payment_schedule, payment")]
    end

    U1 --> O1
    O1 --> S2
    O1 --> S1
    U2 --> S1
    U3 --> S4
    U4 --> S3
    S2 --> D
    S3 --> D
    S4 --> D
    S1 -. "no DB dependency" .-> D
```

### Proposed service boundaries

1. **Pricing & Amortization service** — `LoanCalculator` (base rate, risk spread, LTV adjustment, relationship discount, origination fee, monthly payment, schedule builder) plus `PKG_LENDING.CALC_LATE_FEE` (also pure). Stateless, no persistence.
2. **Eligibility service** — the rule set currently in `LoanApplicationForm.btnSubmit_Click`, merged with the manually-kept-in-sync prequal thresholds in `BorrowerLookupForm.grid_SelectionChanged` (flagged in code as LEND-3987). Migration removes the duplication by making both screens call one service.
3. **Servicing service** — schedule retrieval and payoff quotes (`GET_PAYOFF_AMOUNT` re-implemented in .NET over the data layer; it is read-only SQL, so it ports cleanly).
4. **Borrower service** — borrower search with active-loan counts.
5. **Orchestration** — only the intake flow has real workflow shape today (validate → eligibility → persist application → status `SUBMITTED` → underwriting handoff); it is the natural first Temporal workflow.

### Cleanest first vertical slice: **Pricing & Amortization**

The graph makes this the obvious first cut:

- **No database dependencies.** `LoanCalculator` never touches `OracleDb` — it is the only business-logic component with zero edges into the Oracle subgraph. It can be ported to the .NET 8 service layer without waiting for the Postgres data layer, schema conversion, or Temporal.
- **A behavioral contract already exists.** `tools/ParityCorpusGenerator` emits golden input→output records (`parity/golden/BR-PRC-001…006`, `BR-AMT-001…002`) covering base rate, risk spread, LTV adjustment, relationship discount, priced rate, origination fee, monthly payment, and the amortization schedule — penny-for-penny parity is directly verifiable.
- **Minimal blast radius.** Only `PricingForm` (fully) and `LoanApplicationForm` (its DTI payment estimate) call `LoanCalculator`, so the legacy client can be pointed at the new service screen-by-screen, or run in shadow mode against the corpus.
- **`CALC_LATE_FEE` folds in for free.** It reads no tables, so the one "DB" feature on the pricing screen moves into the same stateless service, eliminating a PL/SQL dependency in slice one.
- **The known rounding risk is contained.** `MonthlyPayment` deliberately reproduces a VB6-era `double` exponentiation for statement compatibility (LEND-4471); the parity corpus pins that behavior during the port.

By contrast, every other candidate slice drags in the data layer on day one: eligibility writes `LOAN_APPLICATION` (and needs the sequence-to-identity conversion), servicing/payoff reads three tables through PL/SQL, and borrower search needs the migrated `BORROWER`/`LOAN` data. Recommended order after pricing: **eligibility** (one insert, removes the duplicated rules), then **borrower search**, then **servicing/payoff** (retiring `PKG_LENDING` last).
