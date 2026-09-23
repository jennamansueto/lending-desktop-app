# Contoso Commercial Lending Desk — Dependency Graph & Cut Lines (Phase 1)

Scope: everything in this repository that participates at runtime — the WinForms client
(`src/LendingDesk`), the Oracle schema and stored code (`database/`), plus the offline
parity corpus generator (`tools/ParityCorpusGenerator`). Every edge below was read out of
the source; no inferred or aspirational dependencies are drawn.

Business-rule IDs use the program families: **BR-ELG** (eligibility), **BR-PQL** (pre-qual),
**BR-PRC** (pricing), **BR-AMT** (amortization), **BR-SVC** (servicing), **BR-DAT**
(declarative data rules). IDs in the `BR-PRC-00x` / `BR-AMT-00x` ranges already exist in
`parity/golden/` and are emitted by the corpus generator; the BR-ELG / BR-PQL / BR-SVC /
BR-DAT numbers below are proposed in this document and are the first assignment of those IDs.

## 1. Component dependency graph (as built)

```mermaid
graph TD
  subgraph Entry
    PROG["Program.Main<br/>src/LendingDesk/Program.cs"]
  end

  subgraph UI["WinForms UI (code-behind = business logic)"]
    MAIN["MainForm<br/>screen: main"]
    APP["LoanApplicationForm<br/>screen: loan-application<br/>BR-ELG-001..008"]
    PRC["PricingForm<br/>screen: pricing"]
    LKP["BorrowerLookupForm<br/>screen: borrower-lookup<br/>BR-PQL-001"]
    STM["StatementsForm<br/>screen: statements<br/>BR-SVC-003 CSV export"]
  end

  subgraph CORE["Core (in-process C# rules)"]
    CALC["LoanCalculator<br/>BR-PRC-001..006, BR-AMT-001..002"]
    ROW["AmortizationRow"]
  end

  subgraph DATA["Data access (ADO.NET, no repository layer)"]
    ODB["OracleDb<br/>Query / Execute / CalcLateFee / GetPayoffAmount"]
  end

  subgraph DB["Oracle (system of record + procedural rules)"]
    PKG["PKG_LENDING"]
    FN1["CALC_LATE_FEE<br/>BR-SVC-001"]
    FN2["GET_PAYOFF_AMOUNT<br/>BR-SVC-002"]
    GEN["generate_schedules.sql<br/>build_schedule (anonymous block)<br/>duplicate of BR-AMT-001/002"]
    SEQ["SEQ_LOAN_APPLICATION"]
    T_BOR[("BORROWER")]
    T_APP[("LOAN_APPLICATION")]
    T_LOAN[("LOAN")]
    T_PS[("PAYMENT_SCHEDULE")]
    T_PAY[("PAYMENT")]
  end

  subgraph TOOLS["Offline tooling"]
    PCG["ParityCorpusGenerator.Program"]
    GOLD["parity/golden/*.json"]
  end

  PROG --> MAIN
  MAIN --> APP
  MAIN --> PRC
  MAIN --> LKP
  MAIN --> STM

  APP --> CALC
  APP --> ODB
  PRC --> CALC
  PRC --> ODB
  LKP --> ODB
  STM --> ODB

  CALC --> ROW

  ODB -->|"INSERT (SaveApplication)"| T_APP
  ODB -->|"NEXTVAL"| SEQ
  ODB -->|"SELECT search + scalar subquery"| T_BOR
  ODB -->|"SELECT COUNT(*) in search"| T_LOAN
  ODB -->|"SELECT schedule rows"| T_PS
  ODB -->|"EXECUTE stored function"| PKG

  PKG --> FN1
  PKG --> FN2
  FN2 -->|"SELECT ANNUAL_RATE / PRINCIPAL / FUNDED_DATE"| T_LOAN
  FN2 -->|"SELECT MIN(BALANCE_AFTER), MAX(DUE_DATE)"| T_PS
  FN2 -->|"SELECT NVL(SUM(LATE_FEE),0)"| T_PAY
  GEN -->|"SELECT"| T_LOAN
  GEN -->|"INSERT"| T_PS

  PCG --> CALC
  PCG --> GOLD

  SEQ -.->|"APP_ID default source"| T_APP
  T_APP -.->|"FK APP_ID"| T_LOAN
  T_BOR -.->|"FK BORROWER_ID"| T_APP
  T_BOR -.->|"FK BORROWER_ID"| T_LOAN
  T_LOAN -.->|"FK LOAN_ID"| T_PS
  T_LOAN -.->|"FK LOAN_ID"| T_PAY
```

Notes on edges that are *absent* and matter:

- `LoanApplicationForm` never reads `BORROWER`; it re-keys credit score, income, collateral
  and years-in-business by hand even though `BORROWER` stores credit score, deposit balance
  and years in business. The borrower row and the application row can therefore disagree.
- `PricingForm` never persists anything. Priced rate, origination fee and schedule are
  display-only; `LOAN.ANNUAL_RATE` / `LOAN.ORIG_FEE` are populated by seed data, not by the
  pricing screen.
- Nothing in the client writes `LOAN`, `PAYMENT_SCHEDULE` or `PAYMENT`. Those are created by
  `database/seed/seed_data.sql` and `database/seed/generate_schedules.sql`. Funding/booking
  and payment posting have no implementation in this repository.

## 2. Screen → table matrix

R = read, W = write, RW = both, — = no access. "via" names the actual statement or stored
function.

| Screen | BORROWER | LOAN_APPLICATION | LOAN | PAYMENT_SCHEDULE | PAYMENT |
|---|---|---|---|---|---|
| `main` (`MainForm`) | — | — | — | — | — |
| `loan-application` (`LoanApplicationForm`) | — | **W** — `INSERT INTO LOAN_APPLICATION (... ) VALUES (SEQ_LOAN_APPLICATION.NEXTVAL, :bid, …, 'SUBMITTED', SYSDATE)` in `SaveApplication` via `OracleDb.Execute` | — | — | — |
| `pricing` (`PricingForm`) | — | — | — | **R** (indirect) — `PKG_LENDING.CALC_LATE_FEE` reads no tables, so no direct access; see note | **R** (indirect) — same note | — |
| `borrower-lookup` (`BorrowerLookupForm`) | **R** — `SELECT B.BORROWER_ID, B.LEGAL_NAME, B.TAX_ID, B.CREDIT_SCORE, B.DEPOSIT_BALANCE, B.YEARS_IN_BUSINESS … FROM BORROWER B WHERE UPPER(B.LEGAL_NAME) LIKE :term OR B.TAX_ID LIKE :term` via `OracleDb.Query` | — | **R** — correlated subquery `(SELECT COUNT(*) FROM LOAN L WHERE L.BORROWER_ID = B.BORROWER_ID) AS ACTIVE_LOANS` in the same statement | — | — |
| `statements` (`StatementsForm`) | — | — | **R** (indirect) — `PKG_LENDING.GET_PAYOFF_AMOUNT` reads `LOAN.ANNUAL_RATE`, `LOAN.PRINCIPAL`, `LOAN.FUNDED_DATE` | **R** — direct: `SELECT PERIOD_NO, DUE_DATE, PAYMENT_AMT, INTEREST_AMT, PRINCIPAL_AMT, BALANCE_AFTER FROM PAYMENT_SCHEDULE WHERE LOAN_ID = :id ORDER BY PERIOD_NO` via `OracleDb.Query`; also indirect via `GET_PAYOFF_AMOUNT` | **R** (indirect) — `GET_PAYOFF_AMOUNT` reads `SUM(PAYMENT.LATE_FEE)` |

Correction to the `pricing` row, stated precisely: `PricingForm` touches the database only
through `OracleDb.CalcLateFee` → `PKG_LENDING.CALC_LATE_FEE`, which is a pure function over
its two arguments and performs **no** table access. `pricing` therefore has **no** table
dependency at all — every number it shows comes from `LoanCalculator` in the client plus one
stateless DB round-trip. It is listed above with "(indirect)" only to make the round-trip
visible; treat the effective access as `—` for all five tables.

Non-screen writers, for completeness:

| Unit | Tables |
|---|---|
| `database/seed/seed_data.sql` | **W** BORROWER, LOAN_APPLICATION, LOAN, PAYMENT |
| `database/seed/generate_schedules.sql` | **R** LOAN, **W** PAYMENT_SCHEDULE |

## 3. Stored-code call graph

```mermaid
graph LR
  PRC["PricingForm.btnLateFee_Click"] --> ODBL["OracleDb.CalcLateFee<br/>CommandType.StoredProcedure"]
  ODBL --> LF["PKG_LENDING.CALC_LATE_FEE<br/>(p_payment_amt, p_days_late)<br/>BR-SVC-001"]
  LF --> PURE["no table access<br/>pure arithmetic"]

  STM["StatementsForm.btnPayoff_Click"] --> ODBP["OracleDb.GetPayoffAmount<br/>CommandType.StoredProcedure"]
  ODBP --> PO["PKG_LENDING.GET_PAYOFF_AMOUNT<br/>(p_loan_id, p_as_of)<br/>BR-SVC-002"]
  PO -->|"ANNUAL_RATE; PRINCIPAL, FUNDED_DATE fallback"| L[("LOAN")]
  PO -->|"MIN(BALANCE_AFTER), MAX(DUE_DATE) WHERE DUE_DATE &lt;= p_as_of"| PS[("PAYMENT_SCHEDULE")]
  PO -->|"NVL(SUM(LATE_FEE),0)"| PAY[("PAYMENT")]
```

**`PKG_LENDING.CALC_LATE_FEE` (BR-SVC-001)**
- Callers: `OracleDb.CalcLateFee` (only caller in the repo), reached from
  `PricingForm.btnLateFee_Click`. No PL/SQL caller — `GET_PAYOFF_AMOUNT` does **not** call it;
  it sums already-persisted `PAYMENT.LATE_FEE` instead, so a fee is computed in one place and
  stored by a process that does not exist in this repository.
- Reads: nothing. Logic only: `days_late <= 10 → 0`; else `ROUND(amt * 0.05, 2)` floored at 25
  and capped at 150.

**`PKG_LENDING.GET_PAYOFF_AMOUNT` (BR-SVC-002)**
- Callers: `OracleDb.GetPayoffAmount` (only caller), reached from
  `StatementsForm.btnPayoff_Click` with `p_as_of = DateTime.Today` — the as-of date is the
  client machine's local date, not a database or business date.
- Reads: `LOAN.ANNUAL_RATE`; `PAYMENT_SCHEDULE.BALANCE_AFTER` / `DUE_DATE` restricted to
  `DUE_DATE <= p_as_of`; falls back to `LOAN.PRINCIPAL` and `LOAN.FUNDED_DATE` when no
  schedule row has matured; `SUM(PAYMENT.LATE_FEE)` over all payments of the loan.
- Result: `ROUND(balance + accrued + late_fees, 2)` with accrual on actual/365 simple interest
  and a negative-accrual floor of 0.
- Latent defects worth carrying into the migration as test cases, not as behavior to preserve
  silently: the late-fee sum is not filtered to *unpaid* fees despite the comment saying
  "unpaid late fees", and `MIN(BALANCE_AFTER)` assumes a monotonically decreasing balance.

## 4. Coupling hot spots

| # | Hot spot | Where | Why it hurts |
|---|---|---|---|
| H1 | Pre-qual thresholds duplicated | `BorrowerLookupForm.grid_SelectionChanged` (660 / 640 / 620) vs. `LoanApplicationForm.btnSubmit_Click` minimum score (`TERM 640`, `LOC 660`, `EQUIP 620`) | Same policy, two transcriptions, kept in sync by a code comment (LEND-3987). BR-PQL-001 and BR-ELG-003 must become one rule. |
| H2 | Amortization implemented twice | `LoanCalculator.MonthlyPayment` / `BuildSchedule` (C#) and `generate_schedules.sql` `build_schedule` (PL/SQL) | Two engines, two rounding implementations (`Math.Pow` on `double` vs. `POWER` on `NUMBER`) for BR-AMT-001/002. Displayed schedule and stored schedule can diverge by pennies. |
| H3 | Business rules in UI code-behind | All of BR-ELG-001..008 live in a WinForms `Click` handler; BR-PQL-001 in a `SelectionChanged` handler | Unreachable from any non-UI caller, untestable without a message pump, and not covered by the parity corpus (which only covers BR-PRC/BR-AMT). |
| H4 | Business rules in the database | `PKG_LENDING.CALC_LATE_FEE`, `PKG_LENDING.GET_PAYOFF_AMOUNT` | Servicing policy is procedural PL/SQL; the target architecture forbids procedural logic in layer 1. No parity corpus exists for BR-SVC. |
| H5 | SQL embedded in forms | `BorrowerLookupForm`, `StatementsForm`, `LoanApplicationForm.SaveApplication` | The UI owns the physical schema: column names, `SEQ_*.NEXTVAL`, `SYSDATE`. Any schema change is a UI change. |
| H6 | Ambient/implicit inputs | `DateTime.Today` (payoff as-of), `SYSDATE` (application `CREATED_AT`), `Environment.UserName` (status bar) | Time comes from three sources (client clock, DB clock, schedule dates); non-deterministic and untestable. |
| H7 | Screen-local state as the only record of a decision | `LoanApplicationForm` writes only the approved application; declines produce a label and nothing else | No audit trail for BR-ELG outcomes. The workflow layer will need decision events that do not exist today. |
| H8 | Re-keyed borrower data | `LoanApplicationForm` asks the user for credit score / years in business that `BORROWER` already holds | BR-ELG decisions can be made on data inconsistent with the system of record. |
| H9 | Rate/fee never persisted | `PricingForm` computes BR-PRC-005 and BR-PRC-006 but writes nothing; `LOAN.ANNUAL_RATE`, `LOAN.ORIG_FEE` are populated outside the app | The pricing decision that produced a booked loan is not recoverable. |
| H10 | Control-typed quirk carried as behavior | `PricingForm.btnLateFee_Click` reuses the Loan Amount textbox as the payment amount (LEND-5102) | A UI wiring bug, currently indistinguishable from a rule; must be fixed, not ported. |
| H11 | Connection-per-call, no transaction scope | `OracleDb.Open()` in every method; `SaveApplication` is a single autocommit `INSERT` | There is no unit of work to carry into the service layer; multi-write use cases have no existing transactional semantics to preserve. |
| H12 | Declarative rules only in DDL | `CHECK (PRODUCT_TYPE IN ('TERM','LOC','EQUIP'))`, `NOT NULL`, `UNIQUE(TAX_ID)`, FKs (BR-DAT-001..004) | Product enumeration exists in three places: the DDL check, `cboProduct.Items`, and the `switch` statements in `LoanCalculator`. |

## 5. Proposed cut lines into the 4 target layers

Target layers: **L1 Data** (Postgres, declarative only) · **L2 Service** (.NET 8, all business
rules) · **L3 Workflow** (Temporal, state transitions only, zero business logic) · **L4 UI**
(Angular micro frontends).

Every code unit in the repository is assigned below; nothing is left unassigned.

### 5.1 Client code units

| Code unit | Target layer | Inversion / removal required |
|---|---|---|
| `Program.Main` | **L4** (replaced) | Delete. The Angular shell's bootstrap replaces the `Application.Run` entry point. |
| `MainForm` | **L4** — shell micro frontend | Keep navigation only. `ShowDialog` modality becomes routes; the "Connected: PROD" status label becomes an environment/identity banner fed by the auth service, not by `Environment.UserName`. |
| `LoanApplicationForm` — layout/controls | **L4** — `loan-application` MFE | Form fields, formats and messages only. |
| `LoanApplicationForm.btnSubmit_Click` — BR-ELG-001 amount floor $25k, BR-ELG-002 amount ceiling $5M, BR-ELG-003 min credit score by product, BR-ELG-004 term band by product, BR-ELG-005 DTI cap, BR-ELG-006 collateral required, BR-ELG-007 LTV cap by product, BR-ELG-008 LOC operating history | **L2** — `EligibilityService.Evaluate(ApplicationRequest) → Decision` | Invert: the handler must stop deciding and start rendering a decision. Per-rule outcomes become structured reason codes (one per BR-ELG id) instead of concatenated strings; the early-`return` cascade becomes a full evaluation so all failing rules are reported. Product/term/score/DTI/LTV limits become a versioned policy table owned by L2, not literals. Add a BR-ELG parity corpus — none exists today. |
| `LoanApplicationForm.SaveApplication` (embedded `INSERT`, `SEQ_LOAN_APPLICATION.NEXTVAL`, `SYSDATE`) | **L2** (repository) + **L1** (table) | Invert: UI-embedded ADO.NET becomes `POST /applications` on the service API. Sequence becomes a Postgres `IDENTITY`/`bigserial`; `SYSDATE` becomes a service-supplied timestamp. Persisting a *declined* application (H7) is a new requirement the workflow layer needs. |
| `LoanApplicationForm.Reject` | **L4** | Presentation of a reason code returned by L2. Carries no policy. |
| `LoanApplicationForm.AddRow` | **L4** | Layout helper; disappears into Angular templates. |
| `PricingForm` — layout/controls | **L4** — `pricing` MFE | Keep inputs, result labels, schedule grid. |
| `PricingForm.btnPrice_Click` | **L4** thin + **L2** | Invert: parse/format stays in L4; the three calculator calls become one `POST /pricing/quote` returning rate, fee, payment and schedule. Remove the client-side calculation path entirely so there is exactly one pricing implementation. |
| `PricingForm.btnLateFee_Click` | **L4** thin + **L2** | Remove the direct stored-function call; call `POST /servicing/late-fee`. Fix LEND-5102 (H10): the payment amount must be its own field. |
| `BorrowerLookupForm` — layout/controls/grid | **L4** — `borrower-lookup` MFE | Keep. |
| `BorrowerLookupForm.btnSearch_Click` (embedded `SELECT` + `ACTIVE_LOANS` subquery) | **L2** (query) + **L1** (tables/index) | Invert to `GET /borrowers?q=`. `UPPER(...) LIKE '%x%'` becomes a proper search predicate in L2's query (Postgres `ILIKE` or trigram index); `ACTIVE_LOANS` becomes a service-computed field with an explicit definition of "active" (today it counts *all* loans regardless of `STATUS`). |
| `BorrowerLookupForm.grid_SelectionChanged` — BR-PQL-001 pre-qual bands | **L2** — same service as BR-ELG-003 | Merge with H1: one `PreQualificationService` consulted by both screens; delete the duplicated thresholds. |
| `LoanCalculator.GetBaseRate` (BR-PRC-001) | **L2** | Move as-is behaviorally; product→base-rate `switch` becomes reference data in L1, read by L2. |
| `LoanCalculator.GetRiskSpread` (BR-PRC-002) | **L2** | Move; band table becomes versioned reference data. |
| `LoanCalculator.GetLtvAdjustment` (BR-PRC-003) | **L2** | Move; same. |
| `LoanCalculator.GetRelationshipDiscount` (BR-PRC-004) | **L2** | Move; deposit balance must come from `BORROWER` via L2, not from a UI textbox. |
| `LoanCalculator.PriceRate`, `RateFloor`, `RateCeiling` (BR-PRC-005) | **L2** | Move; floor/ceiling become policy config. Preserve `MidpointRounding.AwayFromZero` — the parity corpus pins it. |
| `LoanCalculator.CalcOriginationFee` (BR-PRC-006) | **L2** | Move; per-product rate/floor/cap become policy config. |
| `LoanCalculator.MonthlyPayment` (BR-AMT-001) | **L2** | Move. Remove the `double` `Math.Pow` round-trip in favor of a decimal power *only* if the BR-AMT-001 corpus still passes; otherwise keep the documented quirk and pin it with a test. This is the single authority once H2 is resolved. |
| `LoanCalculator.BuildSchedule` (BR-AMT-002) | **L2** | Move, including final-payment drift absorption. Becomes the only schedule generator; the PL/SQL twin is deleted. |
| `AmortizationRow` | **L2** (domain type) + **L4** (DTO) | Split: an L2 domain/response type plus a generated TypeScript interface for L4. |
| `OracleDb.ConnectionString` / `Open` / `Query` / `Execute` | **L2** infrastructure | Replaced by EF Core / Npgsql inside L2. No UI code holds a connection string; `App.config`'s `LendingDb` entry disappears from the client. |
| `OracleDb.CalcLateFee` | **L2** | Becomes a direct call to the re-implemented BR-SVC-001 rule; the stored-procedure invocation is deleted. |
| `OracleDb.GetPayoffAmount` | **L2** | Becomes a direct call to the re-implemented BR-SVC-002 rule; the stored-procedure invocation is deleted. |
| `StatementsForm` — layout/controls | **L4** — `statements` MFE | Keep. |
| `StatementsForm.btnLoad_Click` (embedded `SELECT`) | **L2** (query) + **L1** (table) | Invert to `GET /loans/{id}/schedule`. |
| `StatementsForm.btnExport_Click` (BR-SVC-003 CSV export) | **L4** thin + **L2** | The grid-scraping CSV builder is replaced by a server-rendered export (`GET /loans/{id}/schedule.csv`); the browser downloads it. Writing to `Path.GetTempPath()` has no analogue and is removed. |
| `StatementsForm.btnPayoff_Click` | **L4** thin + **L2** | Call `GET /loans/{id}/payoff?asOf=`. Remove `DateTime.Today` (H6): as-of is an explicit request parameter defaulted by L2's business clock. |

### 5.2 Database code units

| Code unit | Target layer | Inversion / removal required |
|---|---|---|
| `BORROWER`, `LOAN_APPLICATION`, `LOAN`, `PAYMENT_SCHEDULE`, `PAYMENT` tables | **L1** | Port DDL to Postgres. Keep FKs, `NOT NULL`, `UNIQUE(TAX_ID)`, and the `PRODUCT_TYPE` check (BR-DAT-001..004) — declarative constraints are allowed and wanted in L1. `NUMBER(14,2)` → `numeric(14,2)`; `DATE` → `date`/`timestamptz` as appropriate. |
| `SEQ_LOAN_APPLICATION`, `SEQ_LOAN`, `SEQ_PAYMENT` | **L1** | Become identity columns; `NEXTVAL` disappears from application SQL. |
| `IX_APP_BORROWER`, `IX_LOAN_BORROWER`, `IX_PAYMENT_LOAN` | **L1** | Port; add a search index for the borrower name/tax-id lookup. |
| `PKG_LENDING` package spec | **removed** | No package in the target; the spec has no counterpart. |
| `PKG_LENDING.CALC_LATE_FEE` (BR-SVC-001) | **L2** | Re-implement in C# (grace period, 5%, $25 floor, $150 cap) and **drop the PL/SQL function**. Build a BR-SVC-001 parity corpus from the current function before deleting it — it is the only executable statement of the rule. Rounding must match Oracle `ROUND` half-away-from-zero. |
| `PKG_LENDING.GET_PAYOFF_AMOUNT` (BR-SVC-002) | **L2** | Re-implement in C#: balance selection, actual/365 accrual, late-fee sum, non-negative accrual floor. **Drop the PL/SQL function.** Resolve the two latent defects explicitly (unpaid-only fees; balance selection) as deliberate, documented decisions rather than a silent port. |
| `database/seed/generate_schedules.sql` `build_schedule` (duplicate BR-AMT-001/002) | **removed** (logic) / **L2** (regeneration) | Delete the PL/SQL annuity engine. Schedules are produced by the L2 amortization service at booking time and persisted through the repository. Any backfill runs as an L2 job, not a DB block. |
| `database/seed/seed_data.sql` | **L1** dev fixture | Port to a Postgres seed/migration used only in non-production environments; must no longer be the source of `LOAN.ANNUAL_RATE` / `ORIG_FEE` (H9). |
| `database/schema.sql` | **L1** | Becomes the initial migration in the L2 service's migration project. |
| `database/setup-db.sh`, `docker-compose.yml` | **infrastructure** (no runtime layer) | Replaced by the Postgres compose/dev-container definition. |

### 5.3 Tooling, artifacts and missing units

| Code unit | Target layer | Inversion / removal required |
|---|---|---|
| `tools/ParityCorpusGenerator/Program.cs` | **test harness** (cross-layer, non-runtime) | Retarget at the L2 rule services instead of `LoanCalculator`. Extend beyond BR-PRC/BR-AMT to BR-ELG, BR-PQL and BR-SVC — those families have no corpus today and are exactly the ones being rewritten. |
| `parity/golden/*.json` | **test fixtures** | Keep as the acceptance gate for L2; they are the contract for BR-PRC-001..006 and BR-AMT-001..002. |
| `docs/golden/*.png`, `docs/golden/screen-inventory.json` | **L4** test fixtures | Visual/behavioral parity reference for the Angular MFEs. |
| `Contoso.Lending.Desktop.sln`, `LendingDesk.csproj`, `App.config` | **removed** | Retire with the client; `App.config`'s connection string must not survive into any L4 artifact. |
| *(new)* application state machine: SUBMITTED → UNDERWRITING → APPROVED/DECLINED → FUNDED | **L3** | Does not exist today — `STATUS` is a free string set by an `INSERT` literal and by seed data. L3 owns the transitions and owns nothing else: it calls L2 for every decision (eligibility, pricing, schedule generation) and stores no rule. |
| *(new)* servicing/payment posting, late-fee assessment write path | **L3** orchestration + **L2** rules | `PAYMENT.LATE_FEE` is read by BR-SVC-002 but written by no code in this repository. The missing writer becomes an L3 workflow invoking the L2 BR-SVC-001 rule. |
| *(new)* decision audit events for BR-ELG outcomes | **L3** (event history) + **L1** (projection) | Required to close H7; no legacy counterpart. |

### 5.4 Target architecture with cut lines

```mermaid
graph TD
  subgraph L4["L4 — UI (Angular micro frontends)"]
    SHELL["shell (was MainForm)"]
    MFE1["loan-application MFE<br/>presentation only"]
    MFE2["pricing MFE"]
    MFE3["borrower-lookup MFE"]
    MFE4["statements MFE"]
  end

  subgraph L3["L3 — Workflow (Temporal) — state only, zero business logic"]
    WF1["ApplicationWorkflow<br/>SUBMITTED → UNDERWRITING → APPROVED/DECLINED → FUNDED"]
    WF2["ServicingWorkflow<br/>payment posting, late-fee assessment"]
    EVT["decision + audit events"]
  end

  subgraph L2["L2 — Service (.NET 8) — ALL business rules"]
    SVC_ELG["EligibilityService<br/>BR-ELG-001..008"]
    SVC_PQL["PreQualificationService<br/>BR-PQL-001 (merged with BR-ELG-003)"]
    SVC_PRC["PricingService<br/>BR-PRC-001..006"]
    SVC_AMT["AmortizationService<br/>BR-AMT-001..002 (single engine)"]
    SVC_SVCG["ServicingService<br/>BR-SVC-001 late fee, BR-SVC-002 payoff, BR-SVC-003 export"]
    REPO["Repositories / EF Core<br/>(was OracleDb + inline SQL)"]
    POLICY["Policy & reference data<br/>rate tables, caps, product catalog"]
  end

  subgraph L1["L1 — Data (Postgres) — declarative only, no procedural logic"]
    P_BOR[("borrower")]
    P_APP[("loan_application")]
    P_LOAN[("loan")]
    P_PS[("payment_schedule")]
    P_PAY[("payment")]
    CONSTR["constraints, FKs, identities, indexes<br/>BR-DAT-001..004"]
  end

  SHELL --> MFE1
  SHELL --> MFE2
  SHELL --> MFE3
  SHELL --> MFE4

  MFE1 -->|"POST /applications"| WF1
  MFE2 -->|"POST /pricing/quote"| SVC_PRC
  MFE2 -->|"POST /servicing/late-fee"| SVC_SVCG
  MFE3 -->|"GET /borrowers?q="| REPO
  MFE3 -->|"GET /borrowers/{id}/prequal"| SVC_PQL
  MFE4 -->|"GET /loans/{id}/schedule(.csv)"| SVC_SVCG
  MFE4 -->|"GET /loans/{id}/payoff?asOf="| SVC_SVCG

  WF1 -->|"activity: evaluate"| SVC_ELG
  WF1 -->|"activity: price"| SVC_PRC
  WF1 -->|"activity: build schedule"| SVC_AMT
  WF1 --> EVT
  WF2 -->|"activity: assess late fee"| SVC_SVCG
  WF2 --> EVT

  SVC_ELG --> SVC_AMT
  SVC_ELG --> POLICY
  SVC_PQL --> POLICY
  SVC_PRC --> POLICY
  SVC_PRC --> SVC_AMT
  SVC_ELG --> REPO
  SVC_SVCG --> REPO
  SVC_AMT --> REPO
  EVT --> REPO

  REPO --> P_BOR
  REPO --> P_APP
  REPO --> P_LOAN
  REPO --> P_PS
  REPO --> P_PAY
  CONSTR -.-> P_BOR
  CONSTR -.-> P_APP
  CONSTR -.-> P_LOAN
  CONSTR -.-> P_PS
  CONSTR -.-> P_PAY

  CUT1["CUT 1 — UI/Service: every inline ADO.NET statement and every rule in a Click handler crosses into L2 as an HTTP call"]
  CUT2["CUT 2 — Workflow/Service: L3 keeps state transitions only; every decision is an L2 activity"]
  CUT3["CUT 3 — Service/Data: PKG_LENDING and generate_schedules.sql are deleted; L1 keeps declarative constraints only"]

  CUT1 -.-> L4
  CUT1 -.-> L2
  CUT2 -.-> L3
  CUT2 -.-> L2
  CUT3 -.-> L2
  CUT3 -.-> L1
```

### 5.5 Cut-line summary

- **Cut 1 (L4 ⟂ L2)** — `BorrowerLookupForm.btnSearch_Click`, `StatementsForm.btnLoad_Click`,
  `LoanApplicationForm.SaveApplication`, `OracleDb.*`: all UI-embedded ADO.NET becomes service
  API calls. All BR-ELG / BR-PQL logic leaves the `Click`/`SelectionChanged` handlers.
- **Cut 2 (L3 ⟂ L2)** — the application and servicing lifecycles become Temporal workflows
  that hold status and history and call L2 activities for every decision. No threshold,
  rate, or formula may appear in workflow code.
- **Cut 3 (L2 ⟂ L1)** — `PKG_LENDING.CALC_LATE_FEE`, `PKG_LENDING.GET_PAYOFF_AMOUNT` and the
  `build_schedule` PL/SQL block are re-implemented in L2 and dropped from the database.
  Postgres keeps tables, constraints, identities and indexes (BR-DAT) and nothing procedural.
- **Sequencing constraint** — BR-SVC-001/002 have no parity corpus. Generate one against the
  live Oracle functions *before* Cut 3 removes them; otherwise the only executable
  specification of servicing policy is lost.
