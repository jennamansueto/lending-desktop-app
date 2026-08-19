# Phase 1B — Dependency Graph (Legacy Lending Desk)

Documentation-only artifact. Derived by reading every file in `src/`, `tools/`, `database/`
and by querying the live Oracle instance (`gvenzl/oracle-free:23-slim`, schema `LENDING`,
`localhost:1521/FREEPDB1`) via `USER_OBJECTS`, `ALL_DEPENDENCIES`, `USER_ARGUMENTS`,
`USER_CONSTRAINTS`, `USER_SOURCE`, plus live invocation of both stored functions.

Verified build: `dotnet build Contoso.Lending.Desktop.sln` → 0 warnings, 0 errors.

Legend for artifact IDs used throughout: `F-*` form, `C-*` core class, `D-*` data access
member, `P-*` PL/SQL program unit, `T-*` table, `S-*` sequence, `X-*` tool/script.

---

## 0. Artifact inventory (complete)

| ID | Artifact | File / DB object | Size |
|---|---|---|---|
| F-1 | `MainForm` | `src/LendingDesk/Forms/MainForm.cs` | 66 lines |
| F-2 | `LoanApplicationForm` | `src/LendingDesk/Forms/LoanApplicationForm.cs` | 183 lines |
| F-3 | `PricingForm` | `src/LendingDesk/Forms/PricingForm.cs` | 120 lines |
| F-4 | `BorrowerLookupForm` | `src/LendingDesk/Forms/BorrowerLookupForm.cs` | 78 lines |
| F-5 | `StatementsForm` | `src/LendingDesk/Forms/StatementsForm.cs` | 84 lines |
| F-0 | `Program.Main` (STAThread entry point) | `src/LendingDesk/Program.cs` | 17 lines |
| C-1 | `LoanCalculator` (static, 9 members) | `src/LendingDesk/Core/LoanCalculator.cs` | 145 lines |
| C-2 | `AmortizationRow` (DTO, UI-bound) | `src/LendingDesk/Core/LoanCalculator.cs` | same file |
| D-1 | `OracleDb` (6 members) | `src/LendingDesk/Data/OracleDb.cs` | 86 lines |
| CFG | `App.config` (`LendingDb` conn string, `Environment`, `StatementExportPath`) | `src/LendingDesk/App.config` | 12 lines |
| P-1 | `PKG_LENDING` (spec) | `database/plsql/pkg_lending.sql` → `PACKAGE` `VALID`, 11 source lines | |
| P-2 | `PKG_LENDING` (body) | `PACKAGE BODY` `VALID`, 63 source lines | |
| P-1a | `PKG_LENDING.CALC_LATE_FEE(p_payment_amt NUMBER, p_days_late NUMBER) RETURN NUMBER` | `SUBPROGRAM_ID` 1 | |
| P-1b | `PKG_LENDING.GET_PAYOFF_AMOUNT(p_loan_id NUMBER, p_as_of DATE) RETURN NUMBER` | `SUBPROGRAM_ID` 2 | |
| T-1..T-5 | `BORROWER`, `LOAN_APPLICATION`, `LOAN`, `PAYMENT_SCHEDULE`, `PAYMENT` | `database/schema.sql` | 5 tables |
| S-1..S-3 | `SEQ_LOAN_APPLICATION`, `SEQ_LOAN`, `SEQ_PAYMENT` | `database/schema.sql` | 3 sequences |
| X-1 | `ParityCorpusGenerator` | `tools/ParityCorpusGenerator/Program.cs` | 8 golden corpora |
| X-2 | `generate_schedules.sql` (anonymous block, local `build_schedule`) | `database/seed/generate_schedules.sql` | |
| X-3 | `seed_data.sql` | `database/seed/seed_data.sql` | |

Live catalog confirms there are **no views, no triggers, no materialized views, no
standalone procedures/functions, and no other packages** in the `LENDING` schema
(`USER_TRIGGERS` = 0, `USER_VIEWS` = 0; `USER_OBJECTS` contains only the 5 tables, 3
sequences, 9 indexes, and `PKG_LENDING` spec + body). All database business logic is
therefore confined to `PKG_LENDING`.

---

## 1. Component graph (Forms → Core → Data → Oracle)

Every edge below is an actual call site in the code; edge labels give the calling member.

```mermaid
graph TD
    subgraph L4["WinForms client — Forms/ (UI + business logic)"]
        PROG["Program.Main"]
        F1["MainForm"]
        F2["LoanApplicationForm"]
        F3["PricingForm"]
        F4["BorrowerLookupForm"]
        F5["StatementsForm"]
    end

    subgraph CORE["Core/ (calculation library)"]
        BR["LoanCalculator.GetBaseRate"]
        RS["LoanCalculator.GetRiskSpread"]
        LA["LoanCalculator.GetLtvAdjustment"]
        RD["LoanCalculator.GetRelationshipDiscount"]
        PR["LoanCalculator.PriceRate"]
        OF["LoanCalculator.CalcOriginationFee"]
        MP["LoanCalculator.MonthlyPayment"]
        BS["LoanCalculator.BuildSchedule"]
        AR["AmortizationRow (DTO)"]
    end

    subgraph DATA["Data/ (raw ADO.NET)"]
        OPEN["OracleDb.Open / ConnectionString"]
        Q["OracleDb.Query(sql, params)"]
        EX["OracleDb.Execute(sql, params)"]
        CLF["OracleDb.CalcLateFee"]
        GPA["OracleDb.GetPayoffAmount"]
    end

    subgraph ORA["Oracle schema LENDING"]
        PKGF1["PKG_LENDING.CALC_LATE_FEE"]
        PKGF2["PKG_LENDING.GET_PAYOFF_AMOUNT"]
        TB["BORROWER"]
        TLA["LOAN_APPLICATION"]
        TL["LOAN"]
        TPS["PAYMENT_SCHEDULE"]
        TP["PAYMENT"]
        SQA["SEQ_LOAN_APPLICATION"]
    end

    subgraph TOOLS["tools/ + database/seed"]
        X1["ParityCorpusGenerator"]
        X2["generate_schedules.sql :: build_schedule"]
        X3["seed_data.sql"]
    end

    CFGN["App.config :: LendingDb"]
    FS["Local filesystem (Path.GetTempPath)"]

    PROG -->|"Application.Run"| F1
    F1 -->|"btnNewApp.Click → ShowDialog"| F2
    F1 -->|"btnPricing.Click → ShowDialog"| F3
    F1 -->|"btnLookup.Click → ShowDialog"| F4
    F1 -->|"btnStatements.Click → ShowDialog"| F5

    F2 -->|"btnSubmit_Click"| MP
    F2 -->|"btnSubmit_Click"| BR
    F2 -->|"SaveApplication → INSERT"| EX
    F3 -->|"btnPrice_Click"| PR
    F3 -->|"btnPrice_Click"| OF
    F3 -->|"btnPrice_Click"| MP
    F3 -->|"btnPrice_Click → grid.DataSource"| BS
    F3 -->|"btnLateFee_Click"| CLF
    F4 -->|"btnSearch_Click → SELECT"| Q
    F5 -->|"btnLoad_Click → SELECT"| Q
    F5 -->|"btnPayoff_Click"| GPA
    F5 -->|"btnExport_Click → File.WriteAllText"| FS

    PR --> BR
    PR --> RS
    PR --> LA
    PR --> RD
    BS --> MP
    BS --> AR

    Q --> OPEN
    EX --> OPEN
    CLF --> OPEN
    GPA --> OPEN
    OPEN --> CFGN

    Q -->|"OracleDataAdapter.Fill → DataTable"| TB
    Q --> TL
    Q --> TPS
    EX -->|"INSERT"| TLA
    EX -->|"NEXTVAL"| SQA
    CLF -->|"CommandType.StoredProcedure"| PKGF1
    GPA -->|"CommandType.StoredProcedure"| PKGF2

    PKGF2 -->|"SELECT ANNUAL_RATE / PRINCIPAL / FUNDED_DATE"| TL
    PKGF2 -->|"SELECT MIN(BALANCE_AFTER), MAX(DUE_DATE)"| TPS
    PKGF2 -->|"SELECT NVL(SUM(LATE_FEE),0)"| TP

    X1 --> BR
    X1 --> RS
    X1 --> LA
    X1 --> RD
    X1 --> PR
    X1 --> OF
    X1 --> MP
    X1 --> BS
    X2 -->|"SELECT PRINCIPAL, ANNUAL_RATE, TERM_MONTHS, FUNDED_DATE"| TL
    X2 -->|"INSERT"| TPS
    X3 -->|"INSERT"| TB
    X3 --> TLA
    X3 --> TL
    X3 --> TP
```

### 1.1 Complete C# call-edge table

| # | Caller (file:line) | Callee | Notes |
|---|---|---|---|
| 1 | `Program.cs:14` | `MainForm` ctor | single entry point |
| 2 | `MainForm.cs:33` | `LoanApplicationForm.ShowDialog` | modal |
| 3 | `MainForm.cs:36` | `PricingForm.ShowDialog` | modal |
| 4 | `MainForm.cs:39` | `BorrowerLookupForm.ShowDialog` | modal |
| 5 | `MainForm.cs:42` | `StatementsForm.ShowDialog` | modal |
| 6 | `LoanApplicationForm.cs:113` | `LoanCalculator.MonthlyPayment` | est. payment for DTI rule |
| 7 | `LoanApplicationForm.cs:113` | `LoanCalculator.GetBaseRate` | DTI computed at **base** rate, not priced rate |
| 8 | `LoanApplicationForm.cs:169` | `OracleDb.Execute` | `INSERT INTO LOAN_APPLICATION` |
| 9 | `PricingForm.cs:87` | `LoanCalculator.PriceRate` | |
| 10 | `PricingForm.cs:88` | `LoanCalculator.CalcOriginationFee` | |
| 11 | `PricingForm.cs:89` | `LoanCalculator.MonthlyPayment` | |
| 12 | `PricingForm.cs:95` | `LoanCalculator.BuildSchedule` | result bound straight to `DataGridView` |
| 13 | `PricingForm.cs:110` | `OracleDb.CalcLateFee` | → `PKG_LENDING.CALC_LATE_FEE` |
| 14 | `BorrowerLookupForm.cs:44` | `OracleDb.Query` | borrower search + `ACTIVE_LOANS` scalar subquery |
| 15 | `StatementsForm.cs:47` | `OracleDb.Query` | schedule load |
| 16 | `StatementsForm.cs:74` | `OracleDb.GetPayoffAmount` | → `PKG_LENDING.GET_PAYOFF_AMOUNT` |
| 17 | `StatementsForm.cs:66` | `File.WriteAllText` | CSV to `Path.GetTempPath()` |
| 18 | `LoanCalculator.cs:54-57` | `GetBaseRate`, `GetRiskSpread`, `GetLtvAdjustment`, `GetRelationshipDiscount` | inside `PriceRate` |
| 19 | `LoanCalculator.cs:104` | `MonthlyPayment` | inside `BuildSchedule` |
| 20 | `OracleDb.cs:29/45/57/73` | `OracleDb.Open` → `ConnectionString` → `ConfigurationManager` | every DB call opens a fresh connection (no pooling config, no transactions) |
| 21 | `ParityCorpusGenerator/Program.cs:24-31` | all 8 `LoanCalculator` public rule members | golden corpus generation |

---

## 2. Screen → table/column matrix

Reads and writes are resolved through the data-access layer *and* through the stored
functions each screen invokes (transitive DB access shown as "via `PKG_LENDING....`").

| Screen | Table | Access | Columns | Source of the access |
|---|---|---|---|---|
| `MainForm` | — | none | — | no data access; only `Environment.UserName` and a hard-coded `"Connected: PROD (ORCL/lending)"` status label |
| `LoanApplicationForm` | `LOAN_APPLICATION` | **WRITE (INSERT)** | `APP_ID` (`SEQ_LOAN_APPLICATION.NEXTVAL`), `BORROWER_ID`, `PRODUCT_TYPE`, `AMOUNT`, `TERM_MONTHS`, `CREDIT_SCORE`, `DTI`, `LTV`, `STATUS` (literal `'SUBMITTED'`), `CREATED_AT` (`SYSDATE`) | `SaveApplication` (`LoanApplicationForm.cs:169-180`) |
| `LoanApplicationForm` | `SEQ_LOAN_APPLICATION` | READ (NEXTVAL) | — | same INSERT |
| `LoanApplicationForm` | `BORROWER` | *implicit* READ | `BORROWER_ID` (FK `SYS_C008660` validation only) | FK enforcement; the screen never SELECTs the borrower, so `CREDIT_SCORE`/`DEPOSIT_BALANCE`/`YEARS_IN_BUSINESS` are **retyped by the user** instead of read from the system of record |
| `PricingForm` | — | none directly | — | pricing is pure in-memory `LoanCalculator` |
| `PricingForm` | (no table) | READ via `PKG_LENDING.CALC_LATE_FEE` | — | `CALC_LATE_FEE` is table-free (confirmed by `ALL_DEPENDENCIES`: only `SYS.STANDARD`) |
| `BorrowerLookupForm` | `BORROWER` | READ | `BORROWER_ID`, `LEGAL_NAME`, `TAX_ID`, `CREDIT_SCORE`, `DEPOSIT_BALANCE`, `YEARS_IN_BUSINESS` | `btnSearch_Click` (`BorrowerLookupForm.cs:44-51`); predicate `UPPER(LEGAL_NAME) LIKE :term OR TAX_ID LIKE :term` |
| `BorrowerLookupForm` | `LOAN` | READ | `BORROWER_ID` (`COUNT(*)` as `ACTIVE_LOANS`) | correlated scalar subquery in the same SELECT; note it counts **all** loans regardless of `STATUS`, despite the `ACTIVE_LOANS` alias |
| `StatementsForm` | `PAYMENT_SCHEDULE` | READ | `PERIOD_NO`, `DUE_DATE`, `PAYMENT_AMT`, `INTEREST_AMT`, `PRINCIPAL_AMT`, `BALANCE_AFTER` (filtered `LOAN_ID`, ordered `PERIOD_NO`) | `btnLoad_Click` (`StatementsForm.cs:47-50`) |
| `StatementsForm` | `LOAN` | READ via `PKG_LENDING.GET_PAYOFF_AMOUNT` | `ANNUAL_RATE`, `PRINCIPAL`, `FUNDED_DATE`, `LOAN_ID` | `pkg_lending.sql:53,62,63` |
| `StatementsForm` | `PAYMENT_SCHEDULE` | READ via `PKG_LENDING.GET_PAYOFF_AMOUNT` | `BALANCE_AFTER`, `DUE_DATE`, `LOAN_ID` | `pkg_lending.sql:55-59` |
| `StatementsForm` | `PAYMENT` | READ via `PKG_LENDING.GET_PAYOFF_AMOUNT` | `LATE_FEE`, `LOAN_ID` | `pkg_lending.sql:71-74` |
| `StatementsForm` | (filesystem) | WRITE | CSV of the grid columns above | `btnExport_Click`; writes to `Path.GetTempPath()`, **ignoring** `App.config` `StatementExportPath` |

### 2.1 Tables never touched by the application

| Table | Written by | Read by | Consequence |
|---|---|---|---|
| `LOAN` | `seed_data.sql` only | `BorrowerLookupForm` (count), `GET_PAYOFF_AMOUNT` | **funding/booking is not in this application** — no code path creates a `LOAN` from an approved `LOAN_APPLICATION`. That transition happens outside the repo (manual/offline). |
| `PAYMENT_SCHEDULE` | `generate_schedules.sql` only | `StatementsForm`, `GET_PAYOFF_AMOUNT` | schedule persistence is a batch script, while the UI recomputes an *unpersisted* schedule in `PricingForm` |
| `PAYMENT` | `seed_data.sql` only | `GET_PAYOFF_AMOUNT` | **payment posting does not exist in the app**; `DAYS_LATE`/`LATE_FEE` are stored values that no code computes-and-persists, even though `CALC_LATE_FEE` exists |
| `SEQ_LOAN`, `SEQ_PAYMENT` | nothing | nothing | orphaned sequences: present and `VALID` in the live schema, referenced by no program unit or script |
| `LOAN_APPLICATION.STATUS` | app writes only `'SUBMITTED'` | nothing in the app | `'FUNDED'` / `'DECLINED'` values exist in seed data, so the lifecycle is driven by something outside this codebase |

### 2.2 Referential model (live `USER_CONSTRAINTS`)

```
BORROWER(BORROWER_ID PK, TAX_ID UQ)
   ├─< LOAN_APPLICATION(APP_ID PK, BORROWER_ID FK)     [PRODUCT_TYPE CHECK IN ('TERM','LOC','EQUIP')]
   │        └─< LOAN(APP_ID FK)
   └─< LOAN(LOAN_ID PK, BORROWER_ID FK)
            ├─< PAYMENT_SCHEDULE(LOAN_ID+PERIOD_NO PK, LOAN_ID FK)
            └─< PAYMENT(PAYMENT_ID PK, LOAN_ID FK)      [no FK on PERIOD_NO → PAYMENT_SCHEDULE]
```

Note: `PAYMENT.PERIOD_NO` is *not* constrained to `PAYMENT_SCHEDULE(LOAN_ID, PERIOD_NO)`;
`LOAN.PRODUCT_TYPE` has **no** CHECK constraint (unlike `LOAN_APPLICATION.PRODUCT_TYPE`).

---

## 3. Stored-code call graph (verified against the live database)

```mermaid
graph LR
    CS1["C#: PricingForm.btnLateFee_Click"] --> DB1["OracleDb.CalcLateFee"]
    DB1 --> LF["PKG_LENDING.CALC_LATE_FEE"]
    CS2["C#: StatementsForm.btnPayoff_Click"] --> DB2["OracleDb.GetPayoffAmount"]
    DB2 --> PO["PKG_LENDING.GET_PAYOFF_AMOUNT"]
    PO --> TLOAN["LOAN (read)"]
    PO --> TPS["PAYMENT_SCHEDULE (read)"]
    PO --> TPAY["PAYMENT (read)"]
    LF --> STD["SYS.STANDARD only (no table access)"]
    SEED["generate_schedules.sql :: build_schedule (local proc, not stored)"] --> TLOAN
    SEED --> TPS
```

| Program unit | Signature (from `USER_ARGUMENTS`) | C# callers | PL/SQL callers | Tables touched (from `ALL_DEPENDENCIES` + source) | Rule implemented |
|---|---|---|---|---|---|
| `PKG_LENDING.CALC_LATE_FEE` | `p_payment_amt NUMBER IN` (pos 1), `p_days_late NUMBER IN` (pos 2), returns `NUMBER` (pos 0 OUT) | `OracleDb.CalcLateFee` ← `PricingForm.btnLateFee_Click` | none | **none** | 10-day grace; then `ROUND(amt*0.05,2)`, floor $25, cap $150 |
| `PKG_LENDING.GET_PAYOFF_AMOUNT` | `p_loan_id NUMBER IN`, `p_as_of DATE IN`, returns `NUMBER` | `OracleDb.GetPayoffAmount` ← `StatementsForm.btnPayoff_Click` | none | `LOAN` (read), `PAYMENT_SCHEDULE` (read), `PAYMENT` (read) | payoff = balance + accrued interest (actual/365 simple, floored at 0) + `SUM(LATE_FEE)` |

`ALL_DEPENDENCIES` for `OWNER='LENDING'` returns exactly six rows, which is the entire
stored-code dependency surface of the system:

```
PKG_LENDING  PACKAGE       → SYS.STANDARD (PACKAGE)
PKG_LENDING  PACKAGE BODY  → LENDING.LOAN (TABLE)
PKG_LENDING  PACKAGE BODY  → LENDING.PAYMENT (TABLE)
PKG_LENDING  PACKAGE BODY  → LENDING.PAYMENT_SCHEDULE (TABLE)
PKG_LENDING  PACKAGE BODY  → LENDING.PKG_LENDING (PACKAGE)
PKG_LENDING  PACKAGE BODY  → SYS.STANDARD (PACKAGE)
```

There are **no PL/SQL → PL/SQL call edges** (no unit calls the other), no DML inside
`PKG_LENDING` (read-only), and no other schema objects depend on the package.

### 3.1 Live behavioural probes (recorded as migration test vectors)

```
PKG_LENDING.CALC_LATE_FEE(3563.79, 10) = 0        -- grace boundary (inclusive)
PKG_LENDING.CALC_LATE_FEE(3563.79, 11) = 150      -- 5% = 178.19 → capped
PKG_LENDING.CALC_LATE_FEE(100,      30) = 25      -- 5% = 5 → floored
PKG_LENDING.CALC_LATE_FEE(1000000,  30) = 150     -- cap

PKG_LENDING.GET_PAYOFF_AMOUNT(loan, DATE '2026-08-19'):
  loan 1 = 135163.37   loan 2 = 21100.42   loan 3 = 400344.70
  loan 4 = 0.00        loan 5 = 83083.21
```

`loan 4` returning `0.00` is not a data artefact: its 36-month schedule ends 2026-03-10,
so `MIN(BALANCE_AFTER)` over all due rows is the final `0`. See hotspot H-7.

---

## 4. Coupling hotspots

| ID | Hotspot | Where | Why it hurts the migration |
|---|---|---|---|
| H-1 | **Credit-score thresholds duplicated** between eligibility and pre-qualification (`640/660/620` product minima vs. `>=660 / >=640 / >=620` prequal bands) | `LoanApplicationForm.cs:103-105` vs `BorrowerLookupForm.cs:65-68` (comment: "keep in sync manually! LEND-3987") | two literal copies of one policy; any Layer-2 rule engine must reconcile them into a single product-eligibility table, and the UI must stop restating them |
| H-2 | **Amortization math implemented twice** — C# `BuildSchedule`/`MonthlyPayment` and PL/SQL `build_schedule` in `generate_schedules.sql` | `LoanCalculator.cs:87-133` vs `generate_schedules.sql:19-40` | the grid the user sees and the rows stored in `PAYMENT_SCHEDULE` come from different code paths (`Math.Pow` on `double` vs Oracle `POWER` on `NUMBER`); parity must be proven against *both*, and only one implementation may survive |
| H-3 | **Business rules living in the database** (late fee policy, payoff formula, actual/365 convention, fee floor/cap) | `pkg_lending.sql` | these are pure business rules with no data-integrity role; they belong in Layer 2, not in Postgres |
| H-4 | **Business rules living in UI event handlers** — all nine eligibility rules, DTI/LTV derivation, decline messaging | `LoanApplicationForm.btnSubmit_Click` (`:69-159`) | rules are unreachable except by clicking a button; not unit-testable, not callable by any other channel. `PricingForm` is the only screen whose rules were factored out (into `Core`), which is why only pricing/amortization has a golden parity corpus (`parity/golden/BR-PRC-*`, `BR-AMT-*`) and eligibility has none |
| H-5 | **Embedded SQL + schema names bound directly to widgets**: `DataTable` from `OracleDb.Query` is assigned to `grid.DataSource`, and the CSV header re-hard-codes the same column list | `BorrowerLookupForm.cs:44`, `StatementsForm.cs:47,56` | there is no DTO/contract between DB and screen; column renames break the UI and the export format simultaneously. `AmortizationRow` is the only typed grid model |
| H-6 | **Reference data hard-coded in three places**: product list (`ComboBox.Items` in two forms), `PRODUCT_TYPE` CHECK constraint on `LOAN_APPLICATION` (absent on `LOAN`), and `switch` statements in `GetBaseRate`/`CalcOriginationFee` | `PricingForm.cs:32`, `LoanApplicationForm.cs:32`, `schema.sql:17`, `LoanCalculator.cs:19-25,66-83` | adding a product requires edits in C#, in the UI, and a DDL change; rate/fee tables (2014 pricing memo) are compiled constants with no effective-dating |
| H-7 | **Payoff balance selected inconsistently**: `MIN(BALANCE_AFTER)` and `MAX(DUE_DATE)` are aggregated independently, so the balance is the *lowest ever* balance rather than the balance as of the last due date; fully-amortized loans quote `0` and ignore accrued interest and unpaid late fees | `pkg_lending.sql:55-59`; reproduced live (loan 4 → `0.00`) | must be captured as a golden behaviour decision before Layer 2 reimplements payoff: preserve bug-for-bug, or fix with sign-off. Also: payoff silently sums *all* `LATE_FEE` rows, i.e. paid fees are re-charged (no `PAID` flag exists) |
| H-8 | **DTI computed at base rate, not at the priced rate** — eligibility uses `GetBaseRate(product)` while the customer is later priced with risk/LTV/relationship adjustments | `LoanApplicationForm.cs:113` vs `LoanCalculator.PriceRate` | pricing and eligibility disagree on the payment used for affordability; the Layer-2 API must expose both notions explicitly |
| H-9 | **Late-fee screen reuses the Loan Amount textbox as the payment amount** (LEND-5102) | `PricingForm.cs:108` | a UI-only defect that changes computed output; do not carry the quirk into React — it is presentation, not policy |
| H-10 | **No transaction, no unit of work, no orchestration**: every `OracleDb` member opens and closes its own connection; the application insert is a single autocommitted statement; `STATUS` never advances beyond `'SUBMITTED'` and declines are never persisted | `OracleDb.cs:20-52`, `LoanApplicationForm.cs:169` | there is no existing process/state machine to lift into Temporal — the workflow layer must be *authored*, driven by the `LOAN_APPLICATION.STATUS`/`LOAN.STATUS` values found in the data (`SUBMITTED`, `DECLINED`, `FUNDED`, `ACTIVE`) |
| H-11 | **Config drift / environment fiction**: `MainForm` prints a hard-coded `"Connected: PROD (ORCL/lending)"` banner; `App.config` `StatementExportPath` (`C:\LendingDesk\Exports`) is dead — exports actually go to `Path.GetTempPath()`; credentials are in plaintext in `App.config` | `MainForm.cs:46`, `App.config:5,10`, `StatementsForm.cs:65` | connection/secret handling must move to Layer 2 configuration; the UI must never learn a connection string again |
| H-12 | **Duplicated parsing/validation** — each form re-implements `decimal.Parse` / `int.Parse` inside `try/catch (FormatException)` with its own message box | `LoanApplicationForm.cs:73-80`, `PricingForm.cs:80-85,108-109`, `BorrowerLookupForm.cs:60`, `StatementsForm.cs:50,74` | input contracts are per-screen; Layer 2 needs one request-validation schema, and Layer 4 needs field-level validation derived from it |
| H-13 | **Orphaned/asymmetric persistence**: `SEQ_LOAN` and `SEQ_PAYMENT` unused; `PAYMENT`/`PAYMENT_SCHEDULE`/`LOAN` written only by seed scripts; `ACTIVE_LOANS` counts non-active loans | schema vs code | large parts of the domain (funding, payment posting, late-fee assessment) have **no** legacy implementation and are net-new Layer 2/3 work, not migration |

### 4.1 Where the logic sits today (ASCII)

```
                 ┌──────────────────────────────────────────────────────────┐
                 │  WinForms code-behind  (F-2 .. F-5)                      │
   BUSINESS      │  • 9 eligibility rules   • DTI/LTV derivation            │
   LOGIC         │  • prequal bands (dup)   • decline messages              │
   IS SPREAD     │  • parse/validate        • CSV export format             │
   ACROSS        ├──────────────────────────────────────────────────────────┤
   THREE         │  Core/LoanCalculator  (C-1)                              │
   PLACES  ───►  │  • base rate/spread/LTV/relationship • floor+ceiling      │
                 │  • origination fee    • annuity payment + schedule       │
                 ├──────────────────────────────────────────────────────────┤
                 │  PKG_LENDING  (P-1/P-2)                                  │
                 │  • late-fee policy  • payoff formula (actual/365)        │
                 ├──────────────────────────────────────────────────────────┤
                 │  database/seed/generate_schedules.sql  (X-2)             │
                 │  • a SECOND amortization engine (batch)                  │
                 └──────────────────────────────────────────────────────────┘
                        ▲                                    ▲
                   duplicate of                        duplicate of
                 prequal thresholds                   amortization math
```

---

## 5. Proposed cut lines into the target 4-layer architecture

```
┌──────────────────────────────────────────────────────────────────────────┐
│ L4  UI — React                                                           │
│     screens, field formatting, grid/CSV download trigger, nav             │
│     NO rule constants, NO SQL, NO derived money amounts                  │
└───────────────────────────────▲──────────────────────────────────────────┘
                                │ REST/JSON (typed DTOs)
┌───────────────────────────────┴──────────────────────────────────────────┐
│ L3  Workflow — Temporal                                                  │
│     application lifecycle sequencing, retries, timers, human-task waits  │
│     NO thresholds, NO rate/fee math, NO SQL                              │
└───────────────────────────────▲──────────────────────────────────────────┘
                                │ activities → service calls
┌───────────────────────────────┴──────────────────────────────────────────┐
│ L2  Service — .NET 8   ← ALL business rules land here                    │
│     eligibility, pricing, amortization, late fee, payoff, validation     │
└───────────────────────────────▲──────────────────────────────────────────┘
                                │ repositories
┌───────────────────────────────┴──────────────────────────────────────────┐
│ L1  Data — Postgres (system of record)                                   │
│     tables, keys, FKs, CHECKs, reference/rate tables, history            │
│     NO business functions/procedures                                     │
└──────────────────────────────────────────────────────────────────────────┘
```

### 5.1 Artifact-by-artifact target layer

| Legacy artifact | Target layer | Rationale |
|---|---|---|
| `BORROWER`, `LOAN_APPLICATION`, `LOAN`, `PAYMENT_SCHEDULE`, `PAYMENT` | **L1** Postgres | pure system of record; port keys/FKs/`CHECK`s as-is, add the missing `LOAN.PRODUCT_TYPE` check and a `PAYMENT → PAYMENT_SCHEDULE (loan_id, period_no)` FK |
| `SEQ_LOAN_APPLICATION`, `SEQ_LOAN`, `SEQ_PAYMENT` | **L1** | replace with `GENERATED BY DEFAULT AS IDENTITY` / `bigserial`; drop the two unused sequences (H-13) |
| Product/rate/fee constants in `LoanCalculator` (`GetBaseRate`, `RateFloor`, `RateCeiling`, fee rates and floors/caps) | **L1 data + L2 logic** | values become effective-dated reference tables in Postgres (`product`, `base_rate`, `fee_schedule`); the *selection and application* of them stays L2 code. Removes H-6 and gives pricing an audit trail without embedding logic in the DB |
| Risk-spread / LTV-adjustment / relationship-discount bands | **L1 data + L2 logic** | same: banded lookup rows in L1, band evaluation + floor/ceiling clamp + rounding in L2 |
| `LoanCalculator.PriceRate`, `CalcOriginationFee` | **L2** | pure business rules; already isolated and covered by `parity/golden/BR-PRC-*` — lift directly and hold rounding (`MidpointRounding.AwayFromZero`) constant |
| `LoanCalculator.MonthlyPayment`, `BuildSchedule`, `AmortizationRow` | **L2** | one canonical amortization engine; retires H-2 by deleting the PL/SQL twin. `AmortizationRow` becomes a service DTO, not a grid binding |
| Eligibility rules in `LoanApplicationForm.btnSubmit_Click` (amount limits, term limits, min score, DTI cap, collateral required, LTV cap, LOC years-in-business) | **L2** | these are the credit policy; extract into a testable `EligibilityService` returning a structured decision (`approved`, `declineCode`, `declineReason`, `dti`, `ltv`, `estimatedPayment`). Build an eligibility parity corpus *before* the move — none exists today (H-4) |
| Pre-qualification bands in `BorrowerLookupForm` | **L2** | same rule as product minimum score; expose as `GET /borrowers/{id}/prequalified-products` so the single L2 source feeds both screens (retires H-1) |
| `PKG_LENDING.CALC_LATE_FEE` | **L2** | table-free pure function (confirmed by `ALL_DEPENDENCIES`); mechanical port to C#. Postgres gets **no** replacement function |
| `PKG_LENDING.GET_PAYOFF_AMOUNT` | **L2** (with L1 reads via repository) | formula = business rule; the three SELECTs become repository reads (`loan`, `payment_schedule`, `payment`). Decide H-7 (balance aggregation bug, re-charged late fees) explicitly and record the chosen behaviour as a golden test |
| `database/seed/generate_schedules.sql` | **L2** (delete as code) | its only purpose is producing `PAYMENT_SCHEDULE` rows; that becomes an L2 "book loan / generate schedule" operation invoked by L3. Keep the file only as a data-fixture reference for parity comparison |
| `OracleDb.Query` / `Execute` / `Open` / `ConnectionString` | **L2 infrastructure** | replaced by an EF Core / Npgsql repository layer; the embedded SQL in the forms becomes typed queries behind repository methods (retires H-5, H-11) |
| `OracleDb.CalcLateFee`, `OracleDb.GetPayoffAmount` | **deleted** | stored-proc bridges disappear when the rules move to L2 |
| `App.config` connection string / `Environment` / `StatementExportPath` | **L2 configuration** | secrets to a secret store, environment to config; the export path becomes a response/download concern, no server path (retires H-11) |
| `LOAN_APPLICATION.STATUS` / `LOAN.STATUS` transitions (`SUBMITTED → DECLINED / FUNDED`, `ACTIVE`) | **L3** sequencing + **L1** persisted state + **L2** transition writes | today no code advances status (H-10). Temporal owns *when* the next step happens; L2 owns *whether it is allowed* and performs the write |
| Application intake → eligibility → underwriting → funding → schedule generation choreography | **L3** | net-new orchestration: activity per L2 call, timers for SLA, signals for human underwriter decisions, compensation on failure |
| Payment posting / late-fee assessment / dunning (implied by `PAYMENT.DAYS_LATE`, `LATE_FEE`) | **L2** rules + **L3** scheduling | no legacy implementation exists (H-13); L3 provides the recurring/timer trigger, L2 computes the fee via the ported `CALC_LATE_FEE` rule |
| `MainForm` | **L4** | navigation shell → React router/layout; the fake `"Connected: PROD"` banner is dropped |
| `LoanApplicationForm`, `PricingForm`, `BorrowerLookupForm`, `StatementsForm` (layout, labels, grids, colour cues, message boxes) | **L4** | presentation only: forms post DTOs and render the L2 decision, including `DECLINED` reason text returned by the service rather than composed client-side |
| Per-form `decimal.Parse` / `int.Parse` + `FormatException` message boxes | **L4 format validation + L2 authoritative validation** | client-side type/format checks for UX; L2 revalidates every request (H-12) |
| CSV export in `StatementsForm` | **L2** produces bytes, **L4** downloads | the statement format is a business artifact (column set, ordering, `\r\n` line endings) — generate it server-side and stream it; the browser only triggers the download |
| `PricingForm` late-fee button reusing the amount box (LEND-5102) | **L4 — fix, do not port** | a UI wiring defect, not policy (H-9); React uses an explicit payment-amount field |
| `docs/golden/*`, `parity/golden/*`, `ParityCorpusGenerator` | **test assets (all layers)** | the behavioural contract; `parity/golden/BR-*` gates L2, `docs/golden/*.png` + `screen-inventory.json` gate L4. Extend with eligibility, late-fee and payoff corpora (§3.1 probes are the seed vectors) |

### 5.2 Explicitly must NOT move into Layer 3 (Temporal)

Temporal carries **state sequencing only**. The following must never appear in a workflow
or activity body:

1. Any threshold or constant: `$25,000` / `$5,000,000` amount limits, term maxima
   (120/84/36), minimum credit scores (640/660/620), DTI caps (0.40/0.45), LTV caps
   (0.90/0.85/0.80), the 2-years-in-business LOC rule.
2. Rate and fee computation: base rates, risk spread, LTV adjustment, relationship
   discount, the 4.00/12.50 floor and ceiling, origination-fee percentages/floors/caps.
3. Amortization: annuity payment, per-period interest rounding, final-payment drift
   absorption.
4. Late-fee policy (10-day grace, 5%, $25 floor, $150 cap) and payoff math (accrued
   interest, actual/365, late-fee summation).
5. Rounding and money semantics (`MidpointRounding.AwayFromZero`, 2-dp per period) —
   parity lives with the rules in L2.
6. Any SQL, ORM usage, or direct database connection; workflows call L2 activities only.
7. Decision *making* of any kind: a workflow may branch on an L2-returned
   `decision == DECLINED`, but must not evaluate the criteria that produced it.
8. Human-readable business messages (decline reasons, statement text) — returned by L2.

### 5.3 Explicitly must NOT move into Layer 4 (React)

1. Any of the rule constants listed in §5.2 — including the pre-qualification bands,
   which today exist only in the UI (H-1).
2. Derived monetary or ratio values: DTI, LTV, estimated payment, priced rate,
   origination fee, amortization rows, late fee, payoff. The UI displays server-computed
   values; it never computes money.
3. SQL, column names as a data contract, or `DataTable`-style untyped binding — the UI
   consumes versioned DTOs (H-5).
4. Connection strings, credentials, or database/environment identity (H-11).
5. Statement/CSV construction and file-system paths (H-11) — server-generated download.
6. Sequencing/orchestration: no client-driven multi-step "call A then B then mark
   funded"; that is L3's job so it survives a closed browser.
7. Validation as the only gate: client-side checks are UX sugar; L2 revalidates (H-12).

### 5.4 Migration sequencing implied by the graph

1. **L1 first** — port the 5 tables + constraints and add the reference/rate tables; no
   PL/SQL is carried over.
2. **L2 pricing/amortization** — lowest risk: already isolated in `Core` and fully
   covered by `parity/golden/BR-PRC-*` / `BR-AMT-*`.
3. **L2 eligibility** — requires authoring a parity corpus first (none exists), then
   extracting the rules verbatim from `btnSubmit_Click`.
4. **L2 servicing** — port `CALC_LATE_FEE` and `GET_PAYOFF_AMOUNT`, with an explicit
   decision on H-7 before writing the golden vectors.
5. **L3** — net-new workflow over the `STATUS` values; nothing to lift, so it can proceed
   in parallel with step 3 once the L2 contracts are fixed.
6. **L4** — screen-by-screen against `docs/golden/screen-inventory.json`, deleting the
   duplicated rules (H-1) and the LEND-5102 quirk (H-9) as each screen lands.
