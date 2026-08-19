# Dependency Graph & Target-Layer Cut Lines

**Scope:** Contoso Commercial Lending Desk (legacy .NET Framework 4.7.2 WinForms fat client + Oracle).
**Purpose:** document how the system is wired *today* (edges derived from the source, not from the README) and define the cut lines into the 4-layer target architecture:

```
Data (Postgres)  ->  Service (.NET business logic)  ->  Workflow (Temporal-style: sequencing/state ONLY)  ->  UI (Angular micro frontends)
```

**Sources of truth for this document** (every edge below was read out of these files):

| File | Lines | Role |
|---|---|---|
| `src/LendingDesk/Program.cs` | 17 | entry point, `Application.Run(new MainForm())` |
| `src/LendingDesk/Forms/MainForm.cs` | 66 | launcher (4 buttons -> `ShowDialog`) |
| `src/LendingDesk/Forms/LoanApplicationForm.cs` | 183 | intake + **all** eligibility rules in code-behind |
| `src/LendingDesk/Forms/PricingForm.cs` | 120 | pricing/amortization UI + direct DB late-fee call |
| `src/LendingDesk/Forms/BorrowerLookupForm.cs` | 78 | borrower search + duplicated pre-qual thresholds |
| `src/LendingDesk/Forms/StatementsForm.cs` | 84 | schedule grid, CSV export, payoff quote |
| `src/LendingDesk/Core/LoanCalculator.cs` | 145 | pricing + amortization math (static class) |
| `src/LendingDesk/Data/OracleDb.cs` | 86 | raw ADO.NET + 2 stored-function wrappers |
| `database/schema.sql` | 67 | 5 tables, 3 sequences, 3 indexes, declarative rules |
| `database/plsql/pkg_lending.sql` | 80 | `PKG_LENDING`: late fee + payoff (in-DB business logic) |
| `src/LendingDesk/App.config` | 12 | connection string + `Environment=PROD`, `StatementExportPath` |
| `tools/ParityCorpusGenerator/Program.cs` | — | offline harness; references `Core.LoanCalculator` only |

Rule IDs use the orchestrator's authoritative namespace (`BR-ELG/PQL/PRC/AMT/SVC/UI/DAT`). Where this document needed IDs inside the open-ended `BR-UI-*` and `BR-DAT-*` families, they are enumerated here and cross-referenced by file+line; the canonical catalogue lives in `docs/business-rules.md` (owned by another session).

---

## 1. Component graph

Every form, `Core` class, `Data` class, PL/SQL unit and table, with the actual call/reference edges taken from the code.

```mermaid
graph TD
    subgraph EXE["LendingDesk.exe (WinForms fat client, net472)"]
        PROG["Program.Main<br/>Program.cs:10"]
        MAIN["MainForm<br/>MainForm.cs"]
        APPF["LoanApplicationForm<br/>LoanApplicationForm.cs"]
        PRICE["PricingForm<br/>PricingForm.cs"]
        LOOK["BorrowerLookupForm<br/>BorrowerLookupForm.cs"]
        STMT["StatementsForm<br/>StatementsForm.cs"]
        CALC["Core.LoanCalculator (static)<br/>LoanCalculator.cs"]
        ROW["Core.AmortizationRow (DTO)<br/>LoanCalculator.cs:137"]
        DB["Data.OracleDb (static)<br/>OracleDb.cs"]
        CFG["App.config<br/>connectionStrings/LendingDb"]
    end

    subgraph ORA["Oracle FREEPDB1 / schema LENDING"]
        PKG["PKG_LENDING (package)"]
        FLATE["PKG_LENDING.CALC_LATE_FEE<br/>pkg_lending.sql:20"]
        FPAY["PKG_LENDING.GET_PAYOFF_AMOUNT<br/>pkg_lending.sql:43"]
        TBOR[("BORROWER")]
        TAPP[("LOAN_APPLICATION")]
        TLOAN[("LOAN")]
        TPS[("PAYMENT_SCHEDULE")]
        TPAY[("PAYMENT")]
        SEQAPP["SEQ_LOAN_APPLICATION<br/>start 1000"]
        SEQLOAN["SEQ_LOAN (start 5000, unused by app)"]
        SEQPAY["SEQ_PAYMENT (start 90000, unused by app)"]
    end

    FS["Local filesystem<br/>Path.GetTempPath()/loan_&lt;id&gt;_schedule.csv"]

    PROG --> MAIN
    MAIN -->|"ShowDialog, MainForm.cs:33"| APPF
    MAIN -->|"ShowDialog, MainForm.cs:36"| PRICE
    MAIN -->|"ShowDialog, MainForm.cs:39"| LOOK
    MAIN -->|"ShowDialog, MainForm.cs:42"| STMT

    APPF -->|"MonthlyPayment + GetBaseRate, :113"| CALC
    APPF -->|"OracleDb.Execute INSERT, :169"| DB
    PRICE -->|"PriceRate/CalcOriginationFee/MonthlyPayment/BuildSchedule, :87-95"| CALC
    PRICE -->|"OracleDb.CalcLateFee, :110"| DB
    LOOK -->|"OracleDb.Query SELECT, :44"| DB
    STMT -->|"OracleDb.Query SELECT, :47"| DB
    STMT -->|"OracleDb.GetPayoffAmount, :74"| DB
    STMT -->|"File.WriteAllText, :66"| FS

    CALC --> ROW
    PRICE -.->|"grid.DataSource = List&lt;AmortizationRow&gt;, :95"| ROW

    DB --> CFG
    DB -->|"OracleCommand CommandType.StoredProcedure, :58"| FLATE
    DB -->|"OracleCommand CommandType.StoredProcedure, :74"| FPAY
    PKG --- FLATE
    PKG --- FPAY

    DB -->|"inline SELECT from BorrowerLookupForm"| TBOR
    DB -->|"inline scalar subquery COUNT(*) FROM LOAN"| TLOAN
    DB -->|"inline INSERT from LoanApplicationForm"| TAPP
    TAPP -->|"SEQ_LOAN_APPLICATION.NEXTVAL"| SEQAPP
    DB -->|"inline SELECT from StatementsForm"| TPS

    FPAY -->|"SELECT ANNUAL_RATE / PRINCIPAL / FUNDED_DATE"| TLOAN
    FPAY -->|"SELECT MIN(BALANCE_AFTER), MAX(DUE_DATE)"| TPS
    FPAY -->|"SELECT NVL(SUM(LATE_FEE),0)"| TPAY

    TAPP -->|"FK BORROWER_ID"| TBOR
    TLOAN -->|"FK BORROWER_ID"| TBOR
    TLOAN -->|"FK APP_ID (nullable)"| TAPP
    TPS -->|"FK LOAN_ID"| TLOAN
    TPAY -->|"FK LOAN_ID"| TLOAN
```

Observations that the README does **not** state and that matter for the cut:

- `PKG_LENDING.CALC_LATE_FEE` touches **no tables** — it is pure arithmetic that happens to live in the database (`pkg_lending.sql:20-39`).
- `PricingForm` reaches the database **directly** for the late fee (`PricingForm.cs:110` -> `OracleDb.CalcLateFee`) with no `Core` layer in between: the only screen where a business decision is taken by the DB on behalf of the UI.
- `LoanApplicationForm` never reads `BORROWER`; the operator retypes `Borrower ID`, credit score, deposits and years-in-business by hand (`LoanApplicationForm.cs:73-80`), so the application screen and the lookup screen can disagree with the stored borrower record.
- `SEQ_LOAN`, `SEQ_PAYMENT`, `LOAN`, `PAYMENT` and `PAYMENT_SCHEDULE` are **never written** by the client: funding/servicing writes happen outside this application (batch/DBA). The client is read-only against them.
- Declined applications are **not persisted at all** — `SaveApplication` runs only on the approve path (`LoanApplicationForm.cs:143`), always with `STATUS='SUBMITTED'`.
- `Core.LoanCalculator` has zero dependencies on `Data` — it is already a clean, portable service-layer candidate. The `ParityCorpusGenerator` tool depends only on it, which is why it can capture golden records without a database.

---

## 2. Screen -> table matrix

Five screens per `docs/golden/screen-inventory.json`. "Mechanism" distinguishes inline SQL (built in the form) from stored function.

| Screen | Direction | Table.columns | Mechanism | Code |
|---|---|---|---|---|
| **main** (`MainForm`) | — | none | none — launcher only; the "Connected: PROD (ORCL/lending)" status text is a hard-coded literal, not a DB probe | `MainForm.cs:46` |
| **loan-application** (`LoanApplicationForm`) | WRITE | `LOAN_APPLICATION`: `APP_ID` (`SEQ_LOAN_APPLICATION.NEXTVAL`), `BORROWER_ID`, `PRODUCT_TYPE`, `AMOUNT`, `TERM_MONTHS`, `CREDIT_SCORE`, `DTI` (`Math.Round(dti,4)`), `LTV` (`Math.Round(ltv,4)`), `STATUS` (literal `'SUBMITTED'`), `CREATED_AT` (`SYSDATE`) | inline `INSERT` via `OracleDb.Execute` | `LoanApplicationForm.cs:167-181` |
| **loan-application** | READ | none (no borrower validation read; `BORROWER_ID` is trusted and only enforced by the FK) | — | — |
| **pricing** (`PricingForm`) | READ/WRITE tables | none | — | — |
| **pricing** | CALL | no tables touched; passes `p_payment_amt`, `p_days_late` | **stored function** `PKG_LENDING.CALC_LATE_FEE` via `OracleDb.CalcLateFee` | `PricingForm.cs:104-118`, `OracleDb.cs:55-68` |
| **borrower-lookup** (`BorrowerLookupForm`) | READ | `BORROWER`: `BORROWER_ID`, `LEGAL_NAME`, `TAX_ID`, `CREDIT_SCORE`, `DEPOSIT_BALANCE`, `YEARS_IN_BUSINESS`; predicate on `UPPER(LEGAL_NAME) LIKE :term OR TAX_ID LIKE :term`, `ORDER BY LEGAL_NAME` | inline `SELECT` via `OracleDb.Query` | `BorrowerLookupForm.cs:44-51` |
| **borrower-lookup** | READ | `LOAN`: `BORROWER_ID` (correlated `COUNT(*)` aliased `ACTIVE_LOANS` — counts **all** loans, not only `STATUS='ACTIVE'`) | inline correlated scalar subquery | `BorrowerLookupForm.cs:47` |
| **statements** (`StatementsForm`) | READ | `PAYMENT_SCHEDULE`: `PERIOD_NO`, `DUE_DATE`, `PAYMENT_AMT`, `INTEREST_AMT`, `PRINCIPAL_AMT`, `BALANCE_AFTER`; predicate `LOAN_ID = :id`, `ORDER BY PERIOD_NO` | inline `SELECT` via `OracleDb.Query` | `StatementsForm.cs:47-50` |
| **statements** | CALL (reads via function) | `LOAN`: `ANNUAL_RATE`, `PRINCIPAL`, `FUNDED_DATE`; `PAYMENT_SCHEDULE`: `BALANCE_AFTER`, `DUE_DATE`, `LOAN_ID`; `PAYMENT`: `LATE_FEE`, `LOAN_ID` | **stored function** `PKG_LENDING.GET_PAYOFF_AMOUNT` via `OracleDb.GetPayoffAmount` | `StatementsForm.cs:70-81`, `pkg_lending.sql:43-77` |
| **statements** | WRITE (filesystem, not DB) | CSV of whatever is in the grid, header `PERIOD_NO,DUE_DATE,PAYMENT_AMT,INTEREST_AMT,PRINCIPAL_AMT,BALANCE_AFTER`, CRLF line endings, path `Path.GetTempPath()/loan_<id>_schedule.csv` (**not** the configured `StatementExportPath`) | `File.WriteAllText` | `StatementsForm.cs:53-68`, `App.config:10` |

Mechanism summary: **3 inline SQL statements** (1 INSERT, 2 SELECT) and **2 stored-function calls**. There is no ORM, no repository, no transaction scope — each `OracleDb` call opens and closes its own connection (`OracleDb.cs:20-25`).

---

## 3. Stored-code call graph

```mermaid
graph LR
    PRICEUI["PricingForm.btnLateFee_Click<br/>PricingForm.cs:104"]
    STMTUI["StatementsForm.btnPayoff_Click<br/>StatementsForm.cs:70"]
    W1["OracleDb.CalcLateFee(decimal,int)<br/>OracleDb.cs:55"]
    W2["OracleDb.GetPayoffAmount(int,DateTime)<br/>OracleDb.cs:71"]
    F1["CALC_LATE_FEE(p_payment_amt, p_days_late)<br/>BR-SVC-001"]
    F2["GET_PAYOFF_AMOUNT(p_loan_id, p_as_of)<br/>BR-SVC-002"]
    T1[("LOAN")]
    T2[("PAYMENT_SCHEDULE")]
    T3[("PAYMENT")]

    PRICEUI -->|"txtAmount reused as payment amount (LEND-5102)"| W1
    W1 -->|"CommandType.StoredProcedure + RETURN_VALUE"| F1
    F1 -->|"no table access - pure arithmetic"| F1
    STMTUI -->|"loanId, DateTime.Today"| W2
    W2 -->|"CommandType.StoredProcedure + RETURN_VALUE"| F2
    F2 -->|"SELECT ANNUAL_RATE / PRINCIPAL / FUNDED_DATE"| T1
    F2 -->|"SELECT MIN(BALANCE_AFTER), MAX(DUE_DATE) WHERE DUE_DATE <= p_as_of"| T2
    F2 -->|"SELECT NVL(SUM(LATE_FEE),0) - all fees, paid or not"| T3
```

| Stored unit | Signature | C# callers | Tables.columns touched | Rules carried | Notes taken from the code |
|---|---|---|---|---|---|
| `PKG_LENDING.CALC_LATE_FEE` | `(p_payment_amt NUMBER, p_days_late NUMBER) RETURN NUMBER` | `OracleDb.CalcLateFee` (`OracleDb.cs:55-68`) <- `PricingForm.btnLateFee_Click` (`PricingForm.cs:110`) | **none** | BR-SVC-001 | `p_days_late <= 10` -> `0`; else `ROUND(p_payment_amt * 0.05, 2)` (Oracle `ROUND` = half-away-from-zero); floor `25`; cap `150`. Return marshalled as `Convert.ToDecimal(ret.Value.ToString())` — string round-trip. |
| `PKG_LENDING.GET_PAYOFF_AMOUNT` | `(p_loan_id NUMBER, p_as_of DATE) RETURN NUMBER` | `OracleDb.GetPayoffAmount` (`OracleDb.cs:71-84`) <- `StatementsForm.btnPayoff_Click` (`StatementsForm.cs:74`, always `DateTime.Today`) | `LOAN.ANNUAL_RATE`, `LOAN.PRINCIPAL`, `LOAN.FUNDED_DATE`, `LOAN.LOAN_ID`; `PAYMENT_SCHEDULE.BALANCE_AFTER`, `.DUE_DATE`, `.LOAN_ID`; `PAYMENT.LATE_FEE`, `.LOAN_ID` | BR-SVC-002 | Balance = `MIN(BALANCE_AFTER)` over rows with `DUE_DATE <= p_as_of`, last due = `MAX(DUE_DATE)` of the same set; if `NULL`, falls back to `LOAN.PRINCIPAL` / `LOAN.FUNDED_DATE`. Accrued = `ROUND(balance * rate/100 * (p_as_of - last_due)/365, 2)`, floored at 0. Adds `NVL(SUM(LATE_FEE),0)` for **all** payments of the loan. Final `ROUND(.., 2)`. Raises `NO_DATA_FOUND` for an unknown `p_loan_id` (surfaced to the user as a message box). |

There is **no other stored code**: no triggers, no views, no procedures, no functions besides these two (`database/` contains only `schema.sql`, `plsql/pkg_lending.sql` and seed scripts).

---

## 4. Business-logic location census

Line counts are physical source lines of the identified region (inclusive), counted in the files at this commit.

| Rule family | Rule IDs | Where it physically lives today | Location (file:lines) | Lines |
|---|---|---|---|---|
| Eligibility — amount limits | BR-ELG-001, BR-ELG-002 | **UI code-behind** | `LoanApplicationForm.cs:83-92` | 10 |
| Eligibility — term limits | BR-ELG-003 | **UI code-behind** | `LoanApplicationForm.cs:95-100` | 6 |
| Eligibility — min credit score | BR-ELG-004 | **UI code-behind** | `LoanApplicationForm.cs:103-110` | 8 |
| Eligibility — DTI cap (uses `Core` for est. payment at base rate) | BR-ELG-005 | **UI code-behind** (+ call into `Core`) | `LoanApplicationForm.cs:113-120` | 8 |
| Eligibility — collateral required | BR-ELG-006 | **UI code-behind** | `LoanApplicationForm.cs:123-127` | 5 |
| Eligibility — LTV cap | BR-ELG-007 | **UI code-behind** | `LoanApplicationForm.cs:128-134` | 7 |
| Eligibility — LOC years in business | BR-ELG-008 | **UI code-behind** | `LoanApplicationForm.cs:137-141` | 5 |
| Eligibility — decision, ordering, result/decline strings | BR-ELG-009 | **UI code-behind** (evaluation order is the physical statement order; first failure wins, `return` after each `Reject`) | `LoanApplicationForm.cs:82-147` + `Reject` `:161-165` | 71 (5 of which are `Reject`) |
| **Eligibility subtotal** | BR-ELG-001..009 | 100% UI code-behind | `LoanApplicationForm.cs` | **~64** rule lines inside a 183-line form |
| Pre-qualification hint bands (duplicate of BR-ELG-004 thresholds) | BR-PQL-001 (LEND-3987) | **UI code-behind of a different screen** | `BorrowerLookupForm.cs:60-70` (band logic `:64-68`) | 11 (5 band lines) |
| Pricing — base rate | BR-PRC-001 | `Core` static class | `LoanCalculator.cs:17-26` | 10 |
| Pricing — risk spread | BR-PRC-002 | `Core` | `LoanCalculator.cs:28-35` | 8 |
| Pricing — LTV adjustment | BR-PRC-003 | `Core` | `LoanCalculator.cs:37-43` | 7 |
| Pricing — relationship discount | BR-PRC-004 | `Core` | `LoanCalculator.cs:45-50` | 6 |
| Pricing — priced rate (sum, floor 4.00, ceiling 12.50, round 2 AwayFromZero) | BR-PRC-005 | `Core` (floor/ceiling as `const`) | `LoanCalculator.cs:13-14`, `:52-61` | 12 |
| Pricing — origination fee (rate/min per product, TERM cap 25000) | BR-PRC-006 | `Core` | `LoanCalculator.cs:63-85` | 23 |
| **Pricing subtotal** | BR-PRC-001..006 | 100% `Core` | `LoanCalculator.cs` | **66** |
| Amortization — monthly payment (annuity, zero-rate branch, `(decimal)Math.Pow((double)(1m+i), n)`) | BR-AMT-001 | `Core` | `LoanCalculator.cs:87-99` | 13 |
| Amortization — schedule (per-period rounding, `principalPortion >= balance` early termination, final-payment drift absorption, `balance <= 0` break) | BR-AMT-002 | `Core` (+ `AmortizationRow` DTO `:137-144`) | `LoanCalculator.cs:101-134` | 34 (+8 DTO) |
| **Amortization subtotal** | BR-AMT-001..002 | 100% `Core` | `LoanCalculator.cs` | **47** (+8 DTO) |
| Servicing — late fee | BR-SVC-001 | **PL/SQL package body** (+15-line C# marshalling wrapper) | `pkg_lending.sql:5-8` (spec), `:20-39` (body); `OracleDb.cs:55-68` | 24 PL/SQL (+15 C#) |
| Servicing — payoff quote | BR-SVC-002 | **PL/SQL package body** (+15-line C# marshalling wrapper) | `pkg_lending.sql:10-13` (spec), `:43-77` (body); `OracleDb.cs:71-84` | 39 PL/SQL (+15 C#) |
| **Servicing subtotal** | BR-SVC-001..002 | 100% in-database | `pkg_lending.sql` (80-line file) | **63** PL/SQL (+30 C#) |
| UI formatting & behaviours | BR-UI-001..017 (see table below) | **UI code-behind**, interleaved with rules | 5 form files | **~46** behaviour lines + **~144** pure layout lines |
| Declarative DB rules | BR-DAT-001..0nn (see table below) | **Schema DDL** | `schema.sql:1-67` | 67 |

### 4a. UI-layer behaviours (BR-UI family, enumerated here by file+line)

| ID | Behaviour | Location |
|---|---|---|
| BR-UI-001 | Launcher opens each screen modally via `ShowDialog(this)`; four buttons, fixed order/positions | `MainForm.cs:32-42` |
| BR-UI-002 | Status bar literal `"Connected: PROD (ORCL/lending)   |   User: " + Environment.UserName.ToUpperInvariant()` (no live probe) | `MainForm.cs:44-51` |
| BR-UI-003 | Product combo is a fixed `DropDownList` of `TERM, LOC, EQUIP`, default index 0 (`TERM`), on both intake and pricing screens | `LoanApplicationForm.cs:31-33`, `PricingForm.cs:31-33` |
| BR-UI-004 | Approved result text: `"APPROVED FOR UNDERWRITING\nDTI: " + dti("0.000") + "   LTV: " + ltv("0.000") + "\nEst. payment at base rate: " + estPayment("C2")`, `ForeColor = DarkGreen` | `LoanApplicationForm.cs:144-147` |
| BR-UI-005 | Decline rendering: `"DECLINED\n" + reason`, `ForeColor = Firebrick` | `LoanApplicationForm.cs:161-165` |
| BR-UI-006 | DTI/LTV rendered `"0.000"`, thresholds `"0.00"` inside decline reasons | `LoanApplicationForm.cs:118`, `:132` |
| BR-UI-007 | `FormatException` -> message box `"One or more fields contain invalid numbers."` / `"Validation"` / Warning icon (intake and pricing) | `LoanApplicationForm.cs:149-153`, `PricingForm.cs:97-101` |
| BR-UI-008 | Unexpected exception -> message box `"Unexpected error: " + ex.Message` / `"Error"` / Error icon | `LoanApplicationForm.cs:154-158` |
| BR-UI-009 | Initial result label text `"Enter application details and press Submit."` inside a `FixedSingle` border | `LoanApplicationForm.cs:48-51` |
| BR-UI-010 | Pricing outputs: `"Rate: " + rate("0.00") + " %"`, `"Origination fee: " + fee("C2")`, `"Monthly payment: " + payment("C2")`; rate label bold | `PricingForm.cs:48`, `:91-93` |
| BR-UI-011 | Amortization grid is bound directly to `List<AmortizationRow>` (`Period, Payment, Interest, Principal, Balance` column order), read-only, no user rows | `PricingForm.cs:60-62`, `:95` |
| BR-UI-012 | Late-fee box reuses the **loan amount** textbox as the payment amount (**LEND-5102**, preserved verbatim) and renders `"Late fee: " + fee("C2")` | `PricingForm.cs:108-111` |
| BR-UI-013 | Late-fee failure -> message box `"Late fee lookup failed: " + ex.Message` / `"Error"` | `PricingForm.cs:113-117` |
| BR-UI-014 | Borrower grid is full-row select; selection change recomputes the pre-qual hint; any exception blanks the label | `BorrowerLookupForm.cs:31-32`, `:54-75` |
| BR-UI-015 | Pre-qual label text `"Pre-qualified products: " + prequal` in a `FixedSingle` box | `BorrowerLookupForm.cs:34-36`, `:70` |
| BR-UI-016 | CSV export: fixed header line, CRLF terminators, comma separators, raw `Cells[c].Value` (grid-formatted values), file at `Path.Combine(Path.GetTempPath(), "loan_" + id + "_schedule.csv")`, then message box `"Exported to " + path` / `"Export complete"`; `"Load a schedule first."` if the grid is unbound | `StatementsForm.cs:53-68` |
| BR-UI-017 | Payoff label `"Payoff as of " + DateTime.Today.ToShortDateString() + ": " + payoff("C2")`; as-of date is always today (not user-selectable); failure -> `"Payoff lookup failed: " + ex.Message` | `StatementsForm.cs:70-81` |

Pure layout/plumbing (no rules): `MainForm.cs:9-64` (~50), `LoanApplicationForm.cs:23-65` (~42, incl. `AddRow`), `PricingForm.cs:24-74` (~50, incl. `AddRow`), `BorrowerLookupForm.cs:15-39` (~25), `StatementsForm.cs:17-43` (~27).

### 4b. Declarative in-database rules (BR-DAT family, enumerated here from `schema.sql`)

| ID | Declarative rule | Location |
|---|---|---|
| BR-DAT-001 | `BORROWER.BORROWER_ID` PK, `NUMBER(10)` | `schema.sql:5` |
| BR-DAT-002 | `BORROWER.LEGAL_NAME VARCHAR2(200) NOT NULL` | `schema.sql:6` |
| BR-DAT-003 | `BORROWER.TAX_ID VARCHAR2(20) NOT NULL UNIQUE` | `schema.sql:7` |
| BR-DAT-004 | `BORROWER.CREDIT_SCORE NUMBER(4) NOT NULL` (no range CHECK) | `schema.sql:8` |
| BR-DAT-005 | `BORROWER.DEPOSIT_BALANCE NUMBER(14,2) DEFAULT 0 NOT NULL` | `schema.sql:9` |
| BR-DAT-006 | `BORROWER.YEARS_IN_BUSINESS NUMBER(3) DEFAULT 0 NOT NULL` | `schema.sql:10` |
| BR-DAT-007 | `BORROWER.CREATED_AT DATE DEFAULT SYSDATE NOT NULL` | `schema.sql:11` |
| BR-DAT-008 | `LOAN_APPLICATION.APP_ID` PK | `schema.sql:15` |
| BR-DAT-009 | `LOAN_APPLICATION.BORROWER_ID NOT NULL REFERENCES BORROWER` | `schema.sql:16` |
| BR-DAT-010 | `LOAN_APPLICATION.PRODUCT_TYPE NOT NULL CHECK (IN ('TERM','LOC','EQUIP'))` | `schema.sql:17` |
| BR-DAT-011 | `LOAN_APPLICATION.AMOUNT NUMBER(14,2) NOT NULL` (no min/max CHECK — BR-ELG-001/002 are *not* enforced here) | `schema.sql:18` |
| BR-DAT-012 | `LOAN_APPLICATION.TERM_MONTHS NUMBER(4) NOT NULL` (no range CHECK) | `schema.sql:19` |
| BR-DAT-013 | `LOAN_APPLICATION.CREDIT_SCORE NUMBER(4) NOT NULL` | `schema.sql:20` |
| BR-DAT-014 | `LOAN_APPLICATION.DTI NUMBER(6,4)` nullable — precision matches the client's `Math.Round(dti,4)` | `schema.sql:21` |
| BR-DAT-015 | `LOAN_APPLICATION.LTV NUMBER(6,4)` nullable — same 4-dp contract | `schema.sql:22` |
| BR-DAT-016 | `LOAN_APPLICATION.STATUS VARCHAR2(20) DEFAULT 'SUBMITTED' NOT NULL` (no CHECK; seed also uses `FUNDED`/`DECLINED`) | `schema.sql:23` |
| BR-DAT-017 | `LOAN_APPLICATION.CREATED_AT DATE DEFAULT SYSDATE NOT NULL` | `schema.sql:24` |
| BR-DAT-018 | `LOAN.LOAN_ID` PK | `schema.sql:28` |
| BR-DAT-019 | `LOAN.APP_ID` nullable FK to `LOAN_APPLICATION` | `schema.sql:29` |
| BR-DAT-020 | `LOAN.BORROWER_ID NOT NULL` FK to `BORROWER` | `schema.sql:30` |
| BR-DAT-021 | `LOAN.PRODUCT_TYPE VARCHAR2(10) NOT NULL` — **no CHECK constraint** (asymmetric with BR-DAT-010) | `schema.sql:31` |
| BR-DAT-022 | `LOAN.PRINCIPAL NUMBER(14,2) NOT NULL` | `schema.sql:32` |
| BR-DAT-023 | `LOAN.ANNUAL_RATE NUMBER(6,3) NOT NULL` — 3 dp, while the client prices to 2 dp | `schema.sql:33` |
| BR-DAT-024 | `LOAN.TERM_MONTHS NUMBER(4) NOT NULL` | `schema.sql:34` |
| BR-DAT-025 | `LOAN.ORIG_FEE NUMBER(12,2) NOT NULL` | `schema.sql:35` |
| BR-DAT-026 | `LOAN.FUNDED_DATE DATE NOT NULL` (payoff fallback depends on it) | `schema.sql:36` |
| BR-DAT-027 | `LOAN.STATUS VARCHAR2(20) DEFAULT 'ACTIVE' NOT NULL` (no CHECK) | `schema.sql:37` |
| BR-DAT-028 | `PAYMENT_SCHEDULE` composite PK `(LOAN_ID, PERIOD_NO)` | `schema.sql:48` |
| BR-DAT-029 | `PAYMENT_SCHEDULE.LOAN_ID NOT NULL` FK to `LOAN` | `schema.sql:41` |
| BR-DAT-030 | `PAYMENT_SCHEDULE.{PERIOD_NO, DUE_DATE, PAYMENT_AMT, INTEREST_AMT, PRINCIPAL_AMT, BALANCE_AFTER}` all `NOT NULL`, money at `(12,2)` / balance `(14,2)` | `schema.sql:42-47` |
| BR-DAT-031 | `PAYMENT.PAYMENT_ID` PK | `schema.sql:52` |
| BR-DAT-032 | `PAYMENT.LOAN_ID NOT NULL` FK to `LOAN`; **no FK to `PAYMENT_SCHEDULE(LOAN_ID, PERIOD_NO)`** | `schema.sql:53-54` |
| BR-DAT-033 | `PAYMENT.{PAID_DATE, AMOUNT} NOT NULL` | `schema.sql:55-56` |
| BR-DAT-034 | `PAYMENT.DAYS_LATE NUMBER(4) DEFAULT 0 NOT NULL` | `schema.sql:57` |
| BR-DAT-035 | `PAYMENT.LATE_FEE NUMBER(10,2) DEFAULT 0 NOT NULL` (summed unconditionally by BR-SVC-002) | `schema.sql:58` |
| BR-DAT-036 | `SEQUENCE SEQ_LOAN_APPLICATION START WITH 1000` (only sequence used by the client) | `schema.sql:61` |
| BR-DAT-037 | `SEQUENCE SEQ_LOAN START WITH 5000` (unused by the client) | `schema.sql:62` |
| BR-DAT-038 | `SEQUENCE SEQ_PAYMENT START WITH 90000` (unused by the client) | `schema.sql:63` |
| BR-DAT-039 | Indexes `IX_APP_BORROWER`, `IX_LOAN_BORROWER`, `IX_PAYMENT_LOAN` (performance contract for the lookup screen's `ACTIVE_LOANS` subquery and the payoff aggregation) | `schema.sql:65-67` |

Census roll-up by physical home:

| Physical home | Rule families | Approx. rule lines |
|---|---|---|
| UI code-behind (5 forms) | BR-ELG-001..009, BR-PQL-001, BR-UI-001..017 | ~121 (of ~531 form lines) |
| `Core/LoanCalculator.cs` | BR-PRC-001..006, BR-AMT-001..002 | 113 (+8 DTO) |
| `Data/OracleDb.cs` | no rules; plumbing + 2 stored-function marshallers | 86 |
| PL/SQL `PKG_LENDING` | BR-SVC-001..002 | 63 |
| Schema DDL | BR-DAT-001..039 | 67 |

**Nothing in the current system is orchestration.** There is no workflow/state machine anywhere: sequencing is the operator clicking buttons on modal dialogs, and the only persisted state transition is the single `INSERT ... STATUS='SUBMITTED'`.

---

## 5. Proposed cut lines into the 4 target layers

```mermaid
graph TD
    subgraph UI["UI layer - Angular micro frontends (NO calculations, NO decisions)"]
        SHELL["shell: nav, auth, status bar"]
        MFE1["mfe-loan-application"]
        MFE2["mfe-pricing"]
        MFE3["mfe-borrower-lookup"]
        MFE4["mfe-statements"]
    end

    subgraph WF["Workflow layer - Temporal-style (sequencing + state ONLY)"]
        WFA["LoanApplicationWorkflow<br/>submit -> eligibility -> persist -> underwriting handoff"]
        WFB["PayoffQuoteWorkflow<br/>quote -> (optional) document/export"]
        WFC["StatementExportWorkflow<br/>render -> deliver"]
    end

    subgraph SVC["Service layer - .NET 8 business logic (single source of truth)"]
        SELG["EligibilityService<br/>BR-ELG-001..009, BR-PQL-001"]
        SPRC["PricingService<br/>BR-PRC-001..006"]
        SAMT["AmortizationService<br/>BR-AMT-001..002"]
        SSVC["ServicingService<br/>BR-SVC-001..002"]
        SFMT["PresentationContractService<br/>BR-UI-004..006, 010, 015, 016, 017 strings/formats as API-returned values"]
        SREPO["Repositories / query services (no rules)"]
    end

    subgraph DATA["Data layer - Postgres (declarative only)"]
        DDL["Tables, PK/FK, CHECK, NOT NULL, DEFAULT, UNIQUE, sequences<br/>BR-DAT-001..039"]
    end

    MFE1 --> WFA
    MFE2 --> SPRC
    MFE2 --> SAMT
    MFE2 --> SSVC
    MFE3 --> SELG
    MFE3 --> SREPO
    MFE4 --> SREPO
    MFE4 --> WFB
    MFE4 --> WFC
    SHELL --- MFE1
    SHELL --- MFE2
    SHELL --- MFE3
    SHELL --- MFE4

    WFA --> SELG
    WFA --> SAMT
    WFA --> SREPO
    WFB --> SSVC
    WFC --> SREPO

    SELG --> SAMT
    SELG --> SPRC
    SSVC --> SREPO
    SREPO --> DDL
```

### 5a. Unit-of-logic -> target-layer mapping (every unit)

| # | Current unit (file:lines) | Rule IDs carried | Target layer | Target home | Notes / parity obligations |
|---|---|---|---|---|---|
| 1 | `LoanApplicationForm.btnSubmit_Click` amount checks `:83-92` | BR-ELG-001, BR-ELG-002 | **Service** | `EligibilityService.Evaluate` | Must stay first in evaluation order; exact decline strings preserved. |
| 2 | term checks `:95-100` | BR-ELG-003 | **Service** | `EligibilityService` | `maxTerm` table `TERM 120 / EQUIP 84 / LOC 36`; min 12. Message interpolates `maxTerm` and product. |
| 3 | min-score checks `:103-110` | BR-ELG-004 | **Service** | `EligibilityService` | Default 640, `LOC` 660, `EQUIP` 620 — sequential-assignment semantics preserved. |
| 4 | DTI computation + cap `:113-120` | BR-ELG-005 (uses BR-AMT-001, BR-PRC-001) | **Service** | `EligibilityService` -> `AmortizationService.MonthlyPayment(amount, PricingService.GetBaseRate(product), term)` | Est. payment uses the **base** rate, never the priced rate. `dti = (monthlyDebt + estPayment) / (annualIncome / 12m)`; no guard for zero income (`DivideByZeroException`/overflow behaviour must be preserved as-is). |
| 5 | collateral required `:123-127` | BR-ELG-006 | **Service** | `EligibilityService` | Checked *after* DTI, before LTV. |
| 6 | LTV cap `:128-134` | BR-ELG-007 | **Service** | `EligibilityService` | `ltv = amount / collateral`, caps `TERM 0.90 / EQUIP 0.85 / LOC 0.80`. |
| 7 | LOC years in business `:137-141` | BR-ELG-008 | **Service** | `EligibilityService` | Last check evaluated. |
| 8 | approve/decline decision + ordering + `Reject` `:82-147`, `:161-165` | BR-ELG-009 | **Service** (decision) + **UI** (rendering only) | `EligibilityService` returns `{decision, ruleId, reasonText, dti, ltv, estPayment}` | Order is part of the contract: first failing rule wins; the UI must not re-evaluate. |
| 9 | `SaveApplication` INSERT `:167-181` | — (persistence) + BR-DAT-008..017 | **Service** (repository) invoked by **Workflow** | `LoanApplicationRepository.Insert` | 4-dp rounding of DTI/LTV before persistence is a data contract, keep in the repository/service, not the UI. Declines remain unpersisted unless the program explicitly changes scope. |
| 10 | intake parsing/validation `:71-80`, `:149-158` | BR-UI-007, BR-UI-008 | **UI** (field parsing) + **Service** (canonical validation) | remote form + API 400 contract | UI may parse, but must not decide eligibility. |
| 11 | layout/labels `:23-65`, `:48-51`, `:144-147`, `:161-165` | BR-UI-003..006, BR-UI-009 | **UI** | `mfe-loan-application` | Strings/colours become presentation of service-returned decision fields. |
| 12 | `BorrowerLookupForm` search SQL `:44-51` | — (query) | **Service** (query) + **Data** (indexes) | `BorrowerQueryService.Search` | Inline SQL must move behind an API; `UPPER(...) LIKE` + `ORDER BY LEGAL_NAME` semantics and the `ACTIVE_LOANS = COUNT(*) of all loans` quirk preserved. |
| 13 | pre-qual band logic `:60-70` | BR-PQL-001 (LEND-3987) | **Service** | `EligibilityService.PreQualify` | Same thresholds as BR-ELG-004 but **different semantics** (product list, `>=620` -> `EQUIP only`). Must remain a *distinct* rule; do not collapse into BR-ELG-004 during the cut. |
| 14 | `PricingForm.btnPrice_Click` `:80-95` | orchestrates BR-PRC-005, BR-PRC-006, BR-AMT-001, BR-AMT-002 | **UI** -> **Service** call only | `mfe-pricing` -> `POST /pricing/quote` | UI keeps zero math; one round trip returns rate, fee, payment and schedule. |
| 15 | `PricingForm.btnLateFee_Click` `:104-118` | BR-SVC-001 invocation + BR-UI-012 (LEND-5102) | **UI** (input reuse quirk) -> **Service** | `mfe-pricing` -> `POST /servicing/late-fee` | The UI must keep sending the *loan amount* box value as `paymentAmount` to preserve LEND-5102 behaviour; the fee itself is computed in the service layer, **not** the database. |
| 16 | `StatementsForm` schedule query `:47-50` | — (query) | **Service** (query) + **Data** | `ScheduleQueryService.GetByLoan` | Column list/order is the CSV contract (BR-UI-016). |
| 17 | CSV export `:53-68` | BR-UI-016 | **UI** (trigger/render) + **Service** (canonical CSV) | `mfe-statements` + `GET /loans/{id}/schedule.csv` | Header text, CRLF, comma separation must be byte-identical; the temp-path behaviour is a UI/legacy artifact — target is a browser download, and the divergence from `App.config StatementExportPath` is documented, not fixed. |
| 18 | payoff invocation `:70-81` | BR-SVC-002 invocation, BR-UI-017 | **UI** -> **Workflow/Service** | `mfe-statements` -> `POST /servicing/payoff-quote` | As-of date stays "today" unless the program explicitly extends it. |
| 19 | `LoanCalculator.GetBaseRate` `:17-26` | BR-PRC-001 | **Service** | `PricingService` | Unknown product -> `ArgumentException`; preserve as a 4xx contract. |
| 20 | `GetRiskSpread` `:28-35` | BR-PRC-002 | **Service** | `PricingService` | Band boundaries inclusive at 760/720/680/640. |
| 21 | `GetLtvAdjustment` `:37-43` | BR-PRC-003 | **Service** | `PricingService` | `<=0.60`, `<=0.75`, `<=0.85`, else. |
| 22 | `GetRelationshipDiscount` `:45-50` | BR-PRC-004 | **Service** | `PricingService` | `>=250000` -> 0.25, `>=100000` -> 0.10. |
| 23 | `PriceRate` + `RateFloor`/`RateCeiling` `:13-14`, `:52-61` | BR-PRC-005 | **Service** | `PricingService` | Sum then clamp then `Math.Round(x, 2, AwayFromZero)` — clamping happens **before** rounding. |
| 24 | `CalcOriginationFee` `:63-85` | BR-PRC-006 | **Service** | `PricingService` | `TERM 1.00%` min 500 cap 25000; `LOC 0.75%` min 350 (no cap); `EQUIP 1.25%` min 500 (no cap). |
| 25 | `MonthlyPayment` `:87-99` | BR-AMT-001 | **Service** | `AmortizationService` | `(decimal)Math.Pow((double)(1m+i), termMonths)` double round-trip must be reproduced bit-for-bit; zero-rate branch; `termMonths <= 0` throws. |
| 26 | `BuildSchedule` `:101-134` | BR-AMT-002 | **Service** | `AmortizationService` | Per-period `AwayFromZero` rounding, `period == termMonths || principalPortion >= balance` early termination, drift absorbed into the final payment, `balance <= 0` break. |
| 27 | `AmortizationRow` `:137-144` | — (DTO) | **Service** contract (+ UI view model) | API response type | Field order is the grid/CSV column order. |
| 28 | `OracleDb.Query/Execute/Open` `:20-52` | — | **Service** (data access), replaced by Npgsql/EF | repositories | Per-call connection with no transaction is a legacy trait; the service layer may use proper transactions since no behaviour depends on the absence of one. |
| 29 | `OracleDb.CalcLateFee` `:55-68` | BR-SVC-001 marshalling | **Service** | disappears — direct in-process call | Removes the `Convert.ToDecimal(ret.Value.ToString())` string round-trip; verify parity against the DB-produced golden values. |
| 30 | `OracleDb.GetPayoffAmount` `:71-84` | BR-SVC-002 marshalling | **Service** | disappears — direct in-process call | Same; `NO_DATA_FOUND` becomes a 404. |
| 31 | `PKG_LENDING.CALC_LATE_FEE` `pkg_lending.sql:20-39` | BR-SVC-001 | **Service** (moves OUT of the DB) | `ServicingService.CalcLateFee` | Pure arithmetic, no tables. Oracle `ROUND` half-away-from-zero maps to `Math.Round(x, 2, MidpointRounding.AwayFromZero)`. Grace `<= 10` days, 5%, floor 25, cap 150. |
| 32 | `PKG_LENDING.GET_PAYOFF_AMOUNT` `pkg_lending.sql:43-77` | BR-SVC-002 | **Service** (moves OUT of the DB; queries stay in the Data layer) | `ServicingService.GetPayoffQuote` + repository reads | Aggregations (`MIN(BALANCE_AFTER)`, `MAX(DUE_DATE)`, `SUM(LATE_FEE)`) remain SQL; the *decisions* (fallback to principal/funded date, actual/365, floor accrued at 0, final rounding) move to the service. Oracle `DATE - DATE` = days (numeric) must become explicit whole-day arithmetic. |
| 33 | `PKG_LENDING` package spec `:4-14` | — | removed | — | No public DB API in the target. |
| 34 | Tables, PK/FK/CHECK/NOT NULL/DEFAULT/UNIQUE, sequences, indexes `schema.sql:1-67` | BR-DAT-001..039 | **Data** (stays declarative) | Postgres DDL | Oracle `NUMBER(p,s)` -> `numeric(p,s)`; `DATE` -> `date`/`timestamp` per column; `SYSDATE` -> `current_date`; sequences -> `GENERATED BY DEFAULT AS IDENTITY (START WITH ...)` or explicit sequences keeping the start values. |
| 35 | `App.config` connection string + `Environment`, `StatementExportPath` `:1-12` | — (config) | **Service** config | env/secret store | Hard-coded `PROD` label (BR-UI-002) and the unused export path are documented, not fixed. |
| 36 | `MainForm` navigation `:32-53` | BR-UI-001, BR-UI-002 | **UI** | shell | Modal `ShowDialog` becomes routed remotes. |
| 37 | *(absent today)* application state transitions | — | **Workflow** | `LoanApplicationWorkflow` | New: `SUBMITTED -> ...` sequencing/state only. Any threshold or arithmetic here would be a violation. |
| 38 | `tools/ParityCorpusGenerator` | exercises BR-PRC-*, BR-AMT-* | test harness (no layer) | parity suite | Keep pointing at the service layer post-migration. |

### 5b. What must move OUT of the UI layer

All calculations and all decisions. Concretely:

- Every eligibility check and its ordering (BR-ELG-001..009) — currently 100% inside `LoanApplicationForm.btnSubmit_Click`.
- The pre-qualification bands (BR-PQL-001) — currently in `BorrowerLookupForm.grid_SelectionChanged`.
- The DTI/LTV formulas and the 4-dp rounding applied before persistence (`LoanApplicationForm.cs:114`, `:128`, `:179-180`).
- All inline SQL (`BorrowerLookupForm.cs:44-51`, `StatementsForm.cs:47-50`, `LoanApplicationForm.cs:169-181`) — the UI must not know table or column names.
- The direct stored-function invocations (`PricingForm.cs:110`, `StatementsForm.cs:74`): no UI-to-database edge may survive.
- The CSV serialization of business data (`StatementsForm.cs:53-68`) — the byte format is a business artifact, not a view concern.

What legitimately **stays** in the UI: layout, field parsing/format hints, colours and fonts, message-box chrome, grid column ordering, and rendering of strings/numbers the service layer supplies (BR-UI-001..017 as *presentation* of service outputs). The LEND-5102 input reuse stays a UI-level behaviour because it is literally which textbox is read.

### 5c. What must move OUT of the database

- `PKG_LENDING.CALC_LATE_FEE` (BR-SVC-001) — pure business arithmetic with no data access; there is no reason for it to be in the data layer.
- The decision logic inside `PKG_LENDING.GET_PAYOFF_AMOUNT` (BR-SVC-002): the null-balance fallback, actual/365 accrual, the `accrued < 0 -> 0` floor and the final rounding. Its three `SELECT`s stay in the data layer as repository queries.
- The `PKG_LENDING` package itself disappears; the target database exposes tables only.

### 5d. What legitimately stays declarative in the data layer

BR-DAT-001..039: primary keys, foreign keys, `NOT NULL`, `DEFAULT`, `UNIQUE`, the `PRODUCT_TYPE` `CHECK`, numeric precision/scale, sequence start values, and the three indexes. These are integrity and storage contracts, not business decisions. Deliberately **not** added: value-range `CHECK`s for amount/term/score/LTV — those are BR-ELG rules and belong to the service layer; adding them would change behaviour (today an out-of-policy row can be inserted by any non-UI writer).

### 5e. What the workflow layer may contain

Sequencing and state only:

- `LoanApplicationWorkflow`: receive intake -> call `EligibilityService` -> on approve call the persistence activity -> emit the underwriting handoff -> hold application status; on decline, terminate with the decision (mirroring today's non-persistence unless scope changes).
- `PayoffQuoteWorkflow`: quote -> optional document generation -> delivery.
- `StatementExportWorkflow`: fetch schedule -> render CSV via the service -> deliver.

Explicitly forbidden in the workflow layer: any threshold, any rate/fee/payment arithmetic, any rounding, any product-specific branching that decides an outcome. Retries, timers, idempotency keys and status transitions are the only logic allowed. Today's system contains **no** orchestration logic, so nothing migrates *into* this layer from existing code — it is all net-new, which makes accidental business-logic leakage the main risk to police in review.

---

## 6. Micro-frontend decomposition proposal

Shell + one remote per legacy screen (four remotes; the legacy `main` screen becomes the shell). No shared business state between remotes — the service API is the only channel.

```mermaid
graph TD
    SH["shell (host)<br/>routing, auth, status bar (BR-UI-001, BR-UI-002)"]
    R1["remote: loan-application<br/>legacy LoanApplicationForm"]
    R2["remote: pricing<br/>legacy PricingForm"]
    R3["remote: borrower-lookup<br/>legacy BorrowerLookupForm"]
    R4["remote: statements<br/>legacy StatementsForm"]
    API["Service API gateway"]

    SH -->|"route /applications/new"| R1
    SH -->|"route /pricing"| R2
    SH -->|"route /borrowers"| R3
    SH -->|"route /statements"| R4
    R1 --> API
    R2 --> API
    R3 --> API
    R4 --> API
    R3 -.->|"deep link with borrowerId only (URL param, no shared store)"| R1
```

| Remote | Legacy screen | Service API surface it needs | Rule IDs behind that surface |
|---|---|---|---|
| `shell` | `MainForm` | `GET /session` (user, environment label) | BR-UI-001, BR-UI-002 |
| `mfe-loan-application` | `LoanApplicationForm` | `POST /applications:evaluate` (returns decision, ruleId, reason text, dti, ltv, estPayment) ; `POST /applications` (workflow start -> persisted application) ; `GET /products` (TERM/LOC/EQUIP metadata) | BR-ELG-001..009, BR-AMT-001, BR-PRC-001, BR-DAT-008..017 |
| `mfe-pricing` | `PricingForm` | `POST /pricing/quote` -> `{rate, originationFee, monthlyPayment, schedule[]}` ; `POST /servicing/late-fee` -> `{fee}` | BR-PRC-001..006, BR-AMT-001..002, BR-SVC-001 |
| `mfe-borrower-lookup` | `BorrowerLookupForm` | `GET /borrowers?q=` -> rows incl. `activeLoans` ; `GET /borrowers/{id}/prequalification` -> `{products[]}` | BR-PQL-001, BR-DAT-001..007, BR-DAT-039 |
| `mfe-statements` | `StatementsForm` | `GET /loans/{id}/schedule` ; `GET /loans/{id}/schedule.csv` ; `POST /loans/{id}/payoff-quote` (as-of date) | BR-AMT-002 (stored schedule), BR-SVC-002, BR-UI-016, BR-UI-017 |

Boundary rules for the decomposition:

1. No remote imports another remote's components or stores. The only cross-remote flow today is human retyping (lookup -> application); model it as a URL parameter (`?borrowerId=`) plus a service read, never a shared store.
2. Remotes hold **no** thresholds, rates, or formulas. A remote that needs a product's limits fetches them (`GET /products`), so LEND-3987-style duplication cannot reappear in the UI.
3. The pricing remote must not have any data-layer credentials or DB awareness — closing the legacy `PricingForm -> Oracle` edge is a hard acceptance criterion for that remote.
4. Shared UI kit (formatting helpers for `C2`, `0.000`, `0.00`) may be a common library, since formatting is presentation, but the *values* always come from the service layer.

---

## 7. Migration risk register

| # | Coupling point | Evidence (file:lines) | Why it makes the cut hard | Parity risk |
|---|---|---|---|---|
| R1 | Pricing screen calls the database directly for the late fee | `PricingForm.cs:110` -> `OracleDb.cs:55-68` -> `pkg_lending.sql:20` | A UI->DB edge that skips both the service and workflow layers; the rule must be reimplemented in .NET while the old path is still live | Oracle `ROUND` vs `Math.Round` midpoint semantics, and `NUMBER` -> `decimal` marshalling via `ret.Value.ToString()`; any locale/precision difference shows up as cent-level fee drift |
| R2 | LEND-5102: the late-fee call reuses the **loan amount** textbox as the payment amount | `PricingForm.cs:108` | The observable output depends on a UI wiring bug, so a "correct" rebuild produces different numbers | If the new remote sends a real payment amount, every late-fee figure changes; UAT would read as a regression. Must be preserved verbatim |
| R3 | LEND-3987: pre-qual thresholds duplicated from the eligibility screen with *different* outputs | `BorrowerLookupForm.cs:62-68` vs `LoanApplicationForm.cs:103-110` | Tempting to unify; but 640 means "TERM, EQUIP" in one screen and "TERM allowed" in the other, and `>=620` yields "EQUIP only" while `EQUIP` min score is also 620 | Collapsing them changes lookup-screen hints; keeping both duplicates the drift risk. Must be two distinct service operations with two parity suites |
| R4 | `MonthlyPayment` double round-trip `(decimal)Math.Pow((double)(1m+i), n)` | `LoanCalculator.cs:96` | The value depends on IEEE-754 `Math.Pow` and two narrowing/widening conversions; it is *not* the exact annuity value | Any "cleaner" decimal power or `double`-only implementation shifts payments by cents and cascades through the whole schedule (BR-AMT-002) and through DTI (BR-ELG-005). Runtime/platform differences in `Math.Pow` are a live risk on .NET 8 vs net472 |
| R5 | Schedule drift absorption + early termination | `LoanCalculator.cs:110-131` | Two interacting exit conditions (`principalPortion >= balance`, `balance <= 0` break) mean the row count can be **less** than `termMonths` | A reimplementation that always emits `termMonths` rows changes CSV output and stored-schedule comparisons |
| R6 | DTI uses the base rate, not the priced rate | `LoanApplicationForm.cs:113` | Looks like a bug when read next to `PricingService`; a "sensible" fix flips eligibility outcomes | Approve/decline flips at the margin; must be preserved |
| R7 | `GET_PAYOFF_AMOUNT` uses `MIN(BALANCE_AFTER)`/`MAX(DUE_DATE)` over due dates `<= as-of` and sums **all** `PAYMENT.LATE_FEE` (paid or not) | `pkg_lending.sql:55-74` | Semantics rely on the schedule being monotonic and on late fees never being cleared; there is no FK from `PAYMENT` to `PAYMENT_SCHEDULE` (BR-DAT-032) to guarantee it | On non-monotonic or partially-migrated data the numbers differ; also Oracle `DATE - DATE` day arithmetic vs Postgres `date - date` (integer) vs timestamp subtraction (interval) can shift accrued interest |
| R8 | Payoff as-of is hard-wired to `DateTime.Today` (client clock, no timezone) | `StatementsForm.cs:74` | Quotes are non-reproducible and depend on the workstation's clock/timezone vs the DB's `SYSDATE` | Golden payoff values must be captured with a pinned as-of date, or parity tests are non-deterministic |
| R9 | Eligibility short-circuits in physical statement order; only the first failure is reported | `LoanApplicationForm.cs:82-141` | A rules engine or validation framework naturally reports all failures | Changing the reported reason string (or reporting several) breaks BR-ELG-009 parity and any downstream text matching |
| R10 | Declined applications are never persisted; approved ones always land as `STATUS='SUBMITTED'` | `LoanApplicationForm.cs:143`, `:172` | The workflow layer will want a decline state; `STATUS` has no `CHECK` (BR-DAT-016) and seed data contains `FUNDED`/`DECLINED` values the app never writes | Adding decline persistence changes reporting row counts; leaving it out means the workflow's state model has no durable record of declines |
| R11 | Intake re-keys borrower attributes instead of reading `BORROWER` | `LoanApplicationForm.cs:73-80` (no borrower `SELECT`) | The migrated service will naturally read credit score/deposits/years-in-business from the data layer | Service-read values can disagree with what the operator typed, producing different decisions than the legacy run for the same session |
| R12 | `ACTIVE_LOANS` counts all loans, ignoring `LOAN.STATUS` | `BorrowerLookupForm.cs:47` | The column name invites a `WHERE STATUS='ACTIVE'` "fix" during the API rebuild | Lookup grid counts change |
| R13 | CSV export takes grid-**formatted** cell values and writes to `Path.GetTempPath()`, ignoring `App.config StatementExportPath` | `StatementsForm.cs:59-65`, `App.config:10` | The export bytes depend on WinForms/Oracle default formatting (dates especially) rather than on an explicit format string | Date/number formatting differences between the WinForms grid and a server-side CSV writer; also a culture dependency (`ToString()` without `CultureInfo`) |
| R14 | Culture-sensitive parsing/formatting throughout (`decimal.Parse`, `ToString("C2")`, `ToShortDateString`) with no explicit `CultureInfo` | `LoanApplicationForm.cs:74-80`, `PricingForm.cs:81-93`, `StatementsForm.cs:75` | Legacy behaviour is whatever the workstation locale was; a web layer is explicit | Currency symbols, decimal separators and date formats in golden artifacts are locale-bound; parity must pin a culture |
| R15 | No transaction scope; every `OracleDb` call opens its own connection | `OracleDb.cs:20-52` | The insert is a lone autocommit statement; there is no unit of work to preserve | Low behavioural risk, but any new multi-statement transaction changes failure modes (partial writes today become atomic) |
| R16 | Rate precision mismatch: pricing produces 2 dp, `LOAN.ANNUAL_RATE` is `NUMBER(6,3)` (BR-DAT-023), and the client never writes `LOAN` | `LoanCalculator.cs:60`, `schema.sql:33` | Funding happens outside this application, so the priced rate -> stored rate path is unobserved in this codebase | Payoff interest (BR-SVC-002) uses the **stored** 3-dp rate, so an end-to-end rebuild couples pricing rounding to payoff output for the first time |
| R17 | Zero/blank income and other unguarded inputs (`annualIncome = 0` -> divide by zero; `int.Parse` on empty borrower id) | `LoanApplicationForm.cs:114`, `:174`; `StatementsForm.cs:50` | Legacy surfaces raw exceptions in message boxes (BR-UI-007, BR-UI-008) | Web validation returning a friendly 400 changes observable behaviour; decide explicitly rather than by accident |
| R18 | Hard-coded `"Connected: PROD (ORCL/lending)"` status text and `Environment=PROD` in config | `MainForm.cs:46`, `App.config:9` | Environment labelling is cosmetic today; a real environment indicator is a behaviour change | Screenshot/UI parity against `docs/golden/01_main_form.png` |
| R19 | Four sessions, one repo: business rules, data profile, parity corpus and this graph all reference the same rule IDs | this document, `docs/business-rules.md`, `parity/golden/` | ID drift across parallel deliverables would desynchronize the migration contract | `BR-UI-*` and `BR-DAT-*` numbering used here is derived from source order; if the catalogue session numbers them differently, reconcile by file+line (never renumber existing `BR-ELG/PRC/AMT/SVC/PQL` IDs) |

---

## Verification

- **Mermaid**: all four diagrams were parsed and rendered to SVG with `@mermaid-js/mermaid-cli` (`mmdc`) — extracted from this file and validated individually; all four render without errors.
- **Edges**: every edge and every table/column claim above was read from the source at this commit (file:line cited inline). No edge was taken from `README.md`; the README's summary table was cross-checked against the code and found incomplete (it does not mention the `PricingForm -> OracleDb -> PKG_LENDING` edge, the absence of a borrower read on intake, or that the client never writes `LOAN`/`PAYMENT`/`PAYMENT_SCHEDULE`).
- **Build**: `dotnet build Contoso.Lending.Desktop.sln` was run to confirm this documentation-only change leaves the solution buildable.
- **No behaviour change**: this deliverable adds one Markdown file; no source, SQL, config or parity file was modified.
