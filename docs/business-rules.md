# Contoso Commercial Lending Desk — Legacy Business Rule Catalog

Phase 1 modernization artifact. This document is a **complete, deterministic catalog of every
business rule** implemented by the legacy system (`.NET Framework 4.7.2` WinForms client +
Oracle schema/PL-SQL). It is written so the target 4-layer system (Postgres data / .NET 8
service / orchestration workflow / React UI) can be reimplemented **from this document alone**,
penny-for-penny and string-for-string.

Scope of the sweep (all sources read end to end):

| Source | Path |
|---|---|
| WinForms launcher | `src/LendingDesk/Forms/MainForm.cs` |
| Intake + eligibility | `src/LendingDesk/Forms/LoanApplicationForm.cs` |
| Pricing + amortization + late fee | `src/LendingDesk/Forms/PricingForm.cs` |
| Borrower search + pre-qual hint | `src/LendingDesk/Forms/BorrowerLookupForm.cs` |
| Schedule viewer / CSV / payoff | `src/LendingDesk/Forms/StatementsForm.cs` |
| Calculation engine | `src/LendingDesk/Core/LoanCalculator.cs` |
| Data access + stored-function calls | `src/LendingDesk/Data/OracleDb.cs` |
| Entry point | `src/LendingDesk/Program.cs` |
| In-database logic | `database/plsql/pkg_lending.sql` |
| Declarative constraints | `database/schema.sql` |
| Seed / DB-side schedule generation | `database/seed/seed_data.sql`, `database/seed/generate_schedules.sql` |
| Config | `src/LendingDesk/App.config` |
| Behavioral contract | `parity/golden/*.json`, `tools/ParityCorpusGenerator/Program.cs` |
| UI contract | `docs/golden/screen-inventory.json` |

**Rule ID families:** `BR-ELG` eligibility · `BR-PQL` pre-qualification hint · `BR-PRC` pricing ·
`BR-AMT` amortization · `BR-SVC` servicing · `BR-DAT` declarative data constraints ·
`BR-UI` user-visible strings/formatting that are part of behavior.

> **Frozen IDs.** Twenty rule IDs are bound one-to-one to golden corpus files in `parity/golden/`
> and **must keep exactly the meanings below**: `BR-ELG-001`…`BR-ELG-009`, `BR-PQL-001`,
> `BR-PRC-001`…`BR-PRC-006`, `BR-AMT-001`/`BR-AMT-002`, `BR-SVC-001`/`BR-SVC-002`. Where a corpus
> file is a *composite* of several clauses (both servicing rules and `BR-ELG-009`), the clauses are
> documented as separate higher-numbered detail rules in the same family; the corpus ID always
> means what the corpus file means. §10 maps every rule ID to its corpus file or states why it has
> none, in both directions.

> **Preservation mandate.** Every item flagged *QUIRK* is current production behavior and is
> reproduced, not fixed, unless a separate change request is raised. Rounding modes, evaluation
> order and user-visible strings are part of the contract.

---

## 1. Index

| Rule ID | One-line summary | Target layer | Corpus coverage (`parity/golden/…`) or reason |
|---|---|---|---|
| BR-ELG-001 | Loan amount must be ≥ $25,000 | service | `BR-ELG-001_amount_minimum.json` |
| BR-ELG-002 | Loan amount must be ≤ $5,000,000 (desk limit) | service | `BR-ELG-002_amount_maximum.json` |
| BR-ELG-003 | Term must be 12..max months, max = TERM 120 / EQUIP 84 / LOC 36 | service | `BR-ELG-003_term_limits.json` |
| BR-ELG-004 | Credit score must be ≥ product minimum: TERM 640 / LOC 660 / EQUIP 620 | service | `BR-ELG-004_minimum_credit_score.json` |
| BR-ELG-005 | DTI must be ≤ 0.40 for LOC, ≤ 0.45 otherwise | service | `BR-ELG-005_dti_cap.json` |
| BR-ELG-006 | Collateral value must be > 0 | service | `BR-ELG-006_collateral_required.json` |
| BR-ELG-007 | LTV must be ≤ TERM 0.90 / EQUIP 0.85 / LOC 0.80 | service | `BR-ELG-007_ltv_cap.json` |
| BR-ELG-008 | LOC requires ≥ 2 years in business | service | `BR-ELG-008_years_in_business.json` |
| BR-ELG-009 | On pass: persist a SUBMITTED application, then show the approval panel | workflow (+ data) | `BR-ELG-009_approval_result.json` (panel text + DTI/LTV/payment; the INSERT is verified by the L3 data checksum baseline) |
| BR-ELG-010 | Eligibility is evaluated in a fixed order; the first failing rule wins and stops evaluation | service | no own file — asserted by `firedRuleId` on every BR-ELG-001…009 record |
| BR-ELG-011 | All nine intake fields are parsed with `decimal.Parse`/`int.Parse`; any failure aborts with a validation dialog | service (UI shows dialog) | no file — input parsing + dialog, verified at L1 (`docs/golden/screen-inventory.json`) |
| BR-ELG-012 | Estimated payment used for DTI is priced at the **base** rate, not the priced rate | service | no own file — pinned by `estimatedPayment` on the BR-ELG-005/009 records |
| BR-ELG-013 | DTI = (monthly debt service + estimated payment) ÷ (annual income ÷ 12) | service | no own file — pinned by `dti` on the BR-ELG-005/009 records |
| BR-ELG-014 | LTV = loan amount ÷ collateral value | service | no own file — pinned by `ltv` on the BR-ELG-007/009 records |
| BR-ELG-015 | Any non-format exception surfaces as an "Unexpected error" dialog and no approval panel | UI | no file — error dialog, verified at L1 |
| BR-PQL-001 | Borrower lookup pre-qual bands: ≥660 all / ≥640 TERM+EQUIP / ≥620 EQUIP / else refer | service | `BR-PQL-001_prequalification_hint.json` |
| BR-PQL-002 | Pre-qual hint recomputed on every grid selection change; blanked on any error | UI | no file — UI refresh/blanking behavior, verified at L1 |
| BR-PRC-001 | Base rate by product: TERM 6.50 / LOC 7.25 / EQUIP 6.90 | service | `BR-PRC-001_base_rate.json` |
| BR-PRC-002 | Risk spread by credit score band: 0.00 / 0.35 / 0.85 / 1.60 / 2.75 | service | `BR-PRC-002_risk_spread.json` |
| BR-PRC-003 | LTV adjustment: −0.15 / 0.00 / +0.40 / +0.90 | service | `BR-PRC-003_ltv_adjustment.json` |
| BR-PRC-004 | Relationship discount by deposit balance: 0.25 / 0.10 / 0.00 | service | `BR-PRC-004_relationship_discount.json` |
| BR-PRC-005 | Priced rate = base + spread + LTV adj − discount, clamped to [4.00, 12.50], then rounded to 2dp away-from-zero | service | `BR-PRC-005_priced_rate.json` |
| BR-PRC-006 | Origination fee by product with per-product percent, floor and (TERM only) cap | service | `BR-PRC-006_origination_fee.json` |
| BR-PRC-007 | Unknown product type throws `ArgumentException("Unknown product type: " + productType)` | service | no file — exception path; the corpus only feeds valid products. Cover with an L2 unit test (§10.3) |
| BR-PRC-008 | Pricing screen sequence: rate → fee → payment → schedule, all from one click | workflow | no file — screen orchestration, verified at L1; each step has its own corpus file |
| BR-AMT-001 | Monthly payment: standard annuity, zero-rate straight-line branch, 2dp away-from-zero | service | `BR-AMT-001_monthly_payment.json` |
| BR-AMT-002 | Amortization schedule: per-period interest rounding, final payment absorbs drift, early exit at zero balance | service | `BR-AMT-002_amortization_schedule.json` |
| BR-AMT-003 | `termMonths <= 0` throws `ArgumentException("termMonths must be positive")` | service | no file — exception path; cover with an L2 unit test (§10.3) |
| BR-AMT-004 | DB-side schedule generator reproduces BR-AMT-001/002 in PL/SQL and sets due dates via `ADD_MONTHS(funded, p)` | data/service | no file — the generated `PAYMENT_SCHEDULE` rows are verified by the L3 data checksum baseline (`database/checks/baseline.json`) |
| BR-SVC-001 | **Composite late fee**: 10-day inclusive grace, 5% of payment, Oracle `ROUND` 2dp, $25 floor, $150 cap | service | `BR-SVC-001_late_fee.json` |
| BR-SVC-002 | **Composite payoff quote**: schedule balance + actual/365 accrual (floored at 0) + all late fees, `ROUND` 2dp | service | `BR-SVC-002_payoff_quote.json` |
| BR-SVC-003 | Late fee: 10-day grace, inclusive — days late ≤ 10 returns 0 | service | detail of BR-SVC-001 |
| BR-SVC-004 | Late fee = `ROUND(payment × 0.05, 2)` (Oracle half-away-from-zero) | service | detail of BR-SVC-001 |
| BR-SVC-005 | Late fee floor $25, cap $150 | service | detail of BR-SVC-001 |
| BR-SVC-006 | Payoff balance = `MIN(BALANCE_AFTER)` over due rows, falling back to `LOAN.PRINCIPAL` | service | detail of BR-SVC-002 |
| BR-SVC-007 | Payoff accrued interest = balance × (rate/100) × (as_of − last_due) ÷ 365, rounded 2dp (actual/365) | service | detail of BR-SVC-002 |
| BR-SVC-008 | Negative accrued interest is floored at 0 | service | detail of BR-SVC-002 |
| BR-SVC-009 | Payoff adds `SUM(PAYMENT.LATE_FEE)` over **all** payment rows for the loan | service | detail of BR-SVC-002 |
| BR-SVC-010 | Payoff total = `ROUND(balance + accrued + late fees, 2)` | service | detail of BR-SVC-002 |
| BR-SVC-011 | Stored-function results cross the client boundary as `Convert.ToDecimal(ret.Value.ToString())` | service | no file — client-side ADO.NET call contract, not in-database behavior; the corpus was produced *through* this path (§10.3) |
| BR-SVC-012 | Payoff "as of" date is the client workstation's local `DateTime.Today` | service/UI | no file — clock input, not a computation; corpus records use fixed ISO as-of dates |
| BR-DAT-001 | BORROWER: PK, NOT NULLs, UNIQUE tax id, defaults on balance/years/created | data | declarative, verified by the L3 data checksum baseline |
| BR-DAT-002 | LOAN_APPLICATION: FK to borrower, `CHECK (PRODUCT_TYPE IN ('TERM','LOC','EQUIP'))`, STATUS default 'SUBMITTED' | data | declarative, verified by the L3 data checksum baseline |
| BR-DAT-003 | LOAN: FKs, NOT NULLs, `ANNUAL_RATE NUMBER(6,3)`, STATUS default 'ACTIVE' | data | declarative, verified by the L3 data checksum baseline |
| BR-DAT-004 | PAYMENT_SCHEDULE: composite PK (LOAN_ID, PERIOD_NO), all amounts NOT NULL | data | declarative, verified by the L3 data checksum baseline |
| BR-DAT-005 | PAYMENT: FK to loan, DAYS_LATE and LATE_FEE default 0 NOT NULL | data | declarative, verified by the L3 data checksum baseline |
| BR-DAT-006 | Sequences: `SEQ_LOAN_APPLICATION` 1000, `SEQ_LOAN` 5000, `SEQ_PAYMENT` 90000 | data | declarative, verified by the L3 baseline's `sequences` section |
| BR-DAT-007 | Indexes on the borrower/loan foreign-key columns | data | declarative (performance only, no observable behavior) — no corpus coverage needed |
| BR-DAT-008 | Stored DTI/LTV are rounded to 4dp banker's rounding client-side into `NUMBER(6,4)` columns | service/data | no own file — the 4dp values are the persistence form of the `dti`/`ltv` on the BR-ELG-009 records; the stored form is verified by the L3 baseline |
| BR-DAT-009 | Application insert: sequence id, literal `'SUBMITTED'`, `SYSDATE` | data | no file — write path; verified by the L3 data checksum baseline after a submission |
| BR-DAT-010 | Seed corpus: 8 borrowers, 7 applications, 5 loans, 5 payments (demo fixtures) | data | fixture, not a rule — it *is* the `dbState` the BR-SVC-001/002 corpus was recorded against and the input of the L3 baseline |
| BR-DAT-011 | Absent constraints that the target must not silently add | data | declarative negative statement — nothing to execute; enforced by schema review (§10.3) |
| BR-UI-001 | Main form title, header, hint, four navigation buttons, hard-coded status bar | UI | UI presentation, verified at L1 (`docs/golden/01_main_form.png`) |
| BR-UI-002 | Loan application result panel strings and colors (verbatim) | UI | strings pinned by `resultText` on every BR-ELG-001…009 record; colors verified at L1 (`03_loan_application_form.png`) |
| BR-UI-003 | Pricing result label strings: `0.00 %`, `C2`, `C2` | UI | UI presentation, verified at L1 (`02_pricing_form.png`); the values come from BR-PRC-005/006, BR-AMT-001 |
| BR-UI-004 | Late fee label string and failure dialog | UI | UI presentation, verified at L1; the value comes from BR-SVC-001 |
| BR-UI-005 | Borrower search: uppercased substring match on legal name **or** raw tax id, ordered by name | service/data | no file — query semantics over `BORROWER`, whose contents are fixed by the L3 data checksum baseline (§10.3) |
| BR-UI-006 | Pre-qual label string `Pre-qualified products: <list>` | UI | pinned by `labelText` on the BR-PQL-001 records |
| BR-UI-007 | Statements: load schedule by loan id ordered by period | data/UI | no file — read query; the rows it returns are verified by the L3 data checksum baseline |
| BR-UI-008 | CSV export: fixed header, CRLF, temp-path file name, completion dialog | UI | no file — file-output format, verified at L1 (§10.3: add a byte-for-byte export fixture) |
| BR-UI-009 | Payoff label string with short date + `C2` | UI | UI presentation, verified at L1; the value comes from BR-SVC-002 |
| BR-UI-010 | Product combo boxes list TERM/LOC/EQUIP and default to TERM | UI | UI presentation, verified at L1 (`screen-inventory.json` control inventory) |
| BR-UI-011 | Pricing: blank deposit balance is treated as 0 | service | no own file — input normalization; the resulting `depositBalance = 0` case is covered by BR-PRC-004 |
| BR-UI-012 | Amortization grid columns come from `AmortizationRow` property order | UI | UI presentation, verified at L1; row values come from BR-AMT-002 |
| BR-UI-013 | Late Fee (DB) button reuses the Loan Amount textbox as the payment amount (LEND-5102) | UI | UI wiring quirk, verified at L1 (`screen-inventory.json` → pricing `knownQuirks`) |
| BR-UI-014 | Modal navigation: every screen opens as a dialog owned by the main form | UI | UI presentation/navigation, verified at L1 |
| BR-UI-015 | `App.config` `StatementExportPath` is configured but never read | UI/config | configuration statement, not executable behavior — verified by inspection (§10.3) |

Totals by family: **ELG 15 · PQL 2 · PRC 8 · AMT 4 · SVC 12 · DAT 11 · UI 15 = 67 rules.**
Of these, **20** are bound to a golden corpus file (§10.1); the remaining 47 each state why they
have none (§10.2/§10.3).

---

## 2. Eligibility — `BR-ELG-*`

All eligibility rules live in a single click handler:
`src/LendingDesk/Forms/LoanApplicationForm.cs`, `btnSubmit_Click`, lines 69–159
(wired at line 46: `btnSubmit.Click += btnSubmit_Click;`).

### BR-ELG-001 — Minimum loan amount *(frozen — `parity/golden/BR-ELG-001_amount_minimum.json`)*
*Source:* `LoanApplicationForm.cs` lines 83–87 · *Target layer:* service

Declines when `amount < 25000m` (strict; exactly $25,000.00 is allowed).
Reason string, verbatim: `Loan amount below $25,000 minimum.`

### BR-ELG-002 — Maximum loan amount (desk limit) *(frozen — `parity/golden/BR-ELG-002_amount_maximum.json`)*
*Source:* `LoanApplicationForm.cs` lines 88–92 · *Target layer:* service

Declines when `amount > 5000000m` (strict; exactly $5,000,000.00 is allowed).
Reason string, verbatim:
`Loan amount exceeds $5,000,000 desk limit; refer to Credit Committee.`

### BR-ELG-003 — Term bounds by product *(frozen — `parity/golden/BR-ELG-003_term_limits.json`)*
*Source:* `LoanApplicationForm.cs` lines 94–100 · *Target layer:* service

```
maxTerm = product == "EQUIP" ? 84 : (product == "TERM" ? 120 : 36)
```

| Product | Min term (inclusive) | Max term (inclusive) |
|---|---|---|
| TERM | 12 | 120 |
| EQUIP | 12 | 84 |
| LOC | 12 | 36 |

Declines when `termMonths < 12 || termMonths > maxTerm`.
Reason string (interpolated): `Term must be between 12 and {maxTerm} months for product {product}.`
e.g. `Term must be between 12 and 36 months for product LOC.`

*Note:* `LOC` is the fall-through branch — any product other than `EQUIP`/`TERM` gets 36.

### BR-ELG-004 — Minimum credit score by product *(frozen — `parity/golden/BR-ELG-004_minimum_credit_score.json`)*
*Source:* `LoanApplicationForm.cs` lines 102–110 · *Target layer:* service

```
minScore = 640; if (product == "LOC") minScore = 660; if (product == "EQUIP") minScore = 620;
```

| Product | Minimum score (inclusive) |
|---|---|
| TERM (and any unknown product) | 640 |
| LOC | 660 |
| EQUIP | 620 |

Declines when `creditScore < minScore`.
Reason string: `Credit score {creditScore} below product minimum of {minScore}.`
e.g. `Credit score 618 below product minimum of 620.`

### BR-ELG-005 — DTI cap by product *(frozen — `parity/golden/BR-ELG-005_dti_cap.json`)*
*Source:* `LoanApplicationForm.cs` lines 115–120 · *Target layer:* service

`maxDti = product == "LOC" ? 0.40m : 0.45m`. Declines when `dti > maxDti` (strict — exactly at
the cap passes).
Reason string: `DTI {dti:0.000} exceeds maximum {maxDti:0.00}.`
e.g. `DTI 0.478 exceeds maximum 0.45.`
Format specifiers are exactly `0.000` (DTI, always 3 decimals) and `0.00` (cap, 2 decimals).

### BR-ELG-006 — Collateral required *(frozen — `parity/golden/BR-ELG-006_collateral_required.json`)*
*Source:* `LoanApplicationForm.cs` lines 122–127 · *Target layer:* service

Declines when `collateral <= 0m`. Reason string, verbatim: `Collateral value required.`
This check runs **after** the DTI check, so an application failing both reports DTI.

### BR-ELG-007 — LTV cap by product *(frozen — `parity/golden/BR-ELG-007_ltv_cap.json`)*
*Source:* `LoanApplicationForm.cs` lines 129–134 · *Target layer:* service

```
maxLtv = product == "TERM" ? 0.90m : (product == "EQUIP" ? 0.85m : 0.80m)
```

| Product | Max LTV (inclusive) |
|---|---|
| TERM | 0.90 |
| EQUIP | 0.85 |
| LOC (and any unknown product) | 0.80 |

Declines when `ltv > maxLtv` (strict).
Reason string: `LTV {ltv:0.000} exceeds maximum {maxLtv:0.00} for {product}.`
e.g. `LTV 0.923 exceeds maximum 0.90 for TERM.`

### BR-ELG-008 — Operating history for lines of credit *(frozen — `parity/golden/BR-ELG-008_years_in_business.json`)*
*Source:* `LoanApplicationForm.cs` lines 136–141 · *Target layer:* service

Declines when `product == "LOC" && yearsInBusiness < 2`. No history requirement exists for TERM
or EQUIP. Reason string, verbatim: `Lines of credit require at least 2 years in business.`

### BR-ELG-009 — Approval outcome *(frozen — `parity/golden/BR-ELG-009_approval_result.json`)*
*Source:* `LoanApplicationForm.cs` lines 143–147, `SaveApplication` lines 167–181 · *Target layer:* workflow (+ data)

Corpus records for this rule carry `decision = "APPROVED"`, `firedRuleId = "BR-ELG-009"`, the
unrounded `dti`/`ltv`, `estimatedPayment` and the full `resultText` (BR-UI-002); they are also
what pins BR-ELG-012/013/014.

When all eight checks pass, the handler **persists first** (BR-DAT-009) and only then paints the
approval panel (BR-UI-002). If the insert throws (constraint violation, connectivity, unparsable
borrower id), the user sees an error dialog and the panel is not updated — there is no
transaction or compensation around the two steps.

### BR-ELG-010 — Fixed evaluation order, first failure wins
*Source:* `LoanApplicationForm.cs` lines 82–141 · *Target layer:* service

The handler evaluates checks in exactly this order and **returns on the first failure**, so the
declined reason a user sees is deterministic:

1. BR-ELG-001 minimum amount (line 83)
2. BR-ELG-002 maximum amount (line 88)
3. BR-ELG-003 term bounds (line 96)
4. BR-ELG-004 minimum credit score (line 106)
5. BR-ELG-005 DTI cap (line 116)
6. BR-ELG-006 collateral present (line 123)
7. BR-ELG-007 LTV cap (line 130)
8. BR-ELG-008 LOC operating history (line 137)

Only one reason is ever shown; later violations are not reported. Every corpus record in
`BR-ELG-001`…`BR-ELG-009` carries the `firedRuleId` that won, so the order is executable even
though this rule owns no file of its own. The order is observable
behavior and must be preserved by the target service layer (e.g. an application with amount
$10,000 *and* a 900-month term always reports the amount failure).

### BR-ELG-011 — Field parsing precedes all rules
*Source:* `LoanApplicationForm.cs` lines 73–80; catch at 149–153 · *Target layer:* service (UI dialog)

Inputs are read before any rule runs: `product` from the combo box (line 73),
then `decimal.Parse` for amount (74), annual income (76), monthly debt service (77),
collateral value (79); `int.Parse` for term months (75), credit score (78), years in business (80).
Parsing uses the current UI culture (no `CultureInfo` argument).
Any `FormatException` aborts the whole submission with a message box, verbatim:

- Text: `One or more fields contain invalid numbers.`
- Caption: `Validation`, buttons `OK`, icon `Warning`

The result panel is **not** updated in that case — it keeps its previous content.

*QUIRK:* `Borrower ID` is not parsed here. It is parsed later inside `SaveApplication`
(line 174), so a non-numeric borrower id passes all eligibility rules and then fails with the
same "One or more fields contain invalid numbers." dialog *after* the rules ran — with nothing
written to the database.

### BR-ELG-012 — Estimated payment is priced at the base rate
*Source:* `LoanApplicationForm.cs` line 113 · *Target layer:* service

```csharp
decimal estPayment = Core.LoanCalculator.MonthlyPayment(amount, Core.LoanCalculator.GetBaseRate(product), termMonths);
```

The DTI test and the approval panel use the **product base rate** (BR-PRC-001) only — no risk
spread, no LTV adjustment, no relationship discount, no floor/ceiling. The applicant is therefore
tested against a payment lower than the one they will actually be offered whenever the priced
rate exceeds the base rate.

*QUIRK (preserve):* this is a deliberate divergence from BR-PRC-005 and must not be "corrected"
to the priced rate during migration.

An unknown product type here throws (BR-PRC-007) and is caught by BR-ELG-015.

### BR-ELG-013 — DTI formula
*Source:* `LoanApplicationForm.cs` line 114 · *Target layer:* service

```
dti = (monthlyDebt + estPayment) / (annualIncome / 12m)
```

Unrounded `decimal` arithmetic; the value carries full precision into BR-ELG-005 and is only
rounded for display (3dp, BR-UI-002) and for storage (4dp, BR-DAT-008).

*QUIRK:* `annualIncome == 0` raises `DivideByZeroException`, handled by BR-ELG-015 as
`Unexpected error: Attempted to divide by zero.` — there is no explicit income validation.
Negative income produces a negative DTI, which passes the cap.

### BR-ELG-014 — LTV formula
*Source:* `LoanApplicationForm.cs` line 128 · *Target layer:* service

`ltv = amount / collateral`, unrounded `decimal`. Safe from divide-by-zero because of BR-ELG-006.

### BR-ELG-015 — Unexpected error handling
*Source:* `LoanApplicationForm.cs` lines 154–158 · *Target layer:* UI

Any non-`FormatException` exception (DB failure, divide-by-zero, unknown product) shows:

- Text: `Unexpected error: ` + `ex.Message`
- Caption: `Error`, buttons `OK`, icon `Error`

The result panel retains its prior content, including a stale `APPROVED FOR UNDERWRITING`
from a previous submission.

---

## 3. Pre-qualification hint — `BR-PQL-*`

### BR-PQL-001 — Pre-qualification bands *(frozen — `parity/golden/BR-PQL-001_prequalification_hint.json`)*
*Source:* `src/LendingDesk/Forms/BorrowerLookupForm.cs` lines 62–68, in `grid_SelectionChanged`
(wired at line 32: `grid.SelectionChanged += grid_SelectionChanged;`) · *Target layer:* service

Evaluated on the selected row's `CREDIT_SCORE`, in this order:

| Condition | Product list string |
|---|---|
| `score >= 660` | `TERM, LOC, EQUIP` |
| `score >= 640` | `TERM, EQUIP` |
| `score >= 620` | `EQUIP only` |
| otherwise | `None — refer to special assets` (em dash U+2014) |

*QUIRK (LEND-3987, comment at lines 62–64 "keep in sync manually!"):* these thresholds are a
2016 copy of the eligibility minimums and have **drifted**. `TERM` is advertised only from 660
here while BR-ELG-004 approves TERM from 640; the 640–659 band advertises `TERM, EQUIP` while
BR-ELG-004 would decline neither. See §9.1 for the full divergence table. Preserve both behaviors.

### BR-PQL-002 — Hint refresh and failure behavior
*Source:* `BorrowerLookupForm.cs` lines 54–75 · *Target layer:* UI

- Recomputed on every `SelectionChanged`, including selection changes caused by re-binding the
  grid after a search.
- `if (grid.SelectedRows.Count == 0) return;` — the label keeps its previous text when the
  selection is cleared (it is not blanked).
- The whole body is wrapped in `try { } catch { lblEligibility.Text = string.Empty; }` — any
  failure (missing/NULL `CREDIT_SCORE` cell) silently blanks the label with no dialog.
- Output string: BR-UI-006.

---

## 4. Pricing — `BR-PRC-*`

All in `src/LendingDesk/Core/LoanCalculator.cs` (static class; file header notes rounding
behavior may not change without Finance sign-off — ticket LEND-4471).
Constants: `RateFloor = 4.00m` (line 13), `RateCeiling = 12.50m` (line 14).

### BR-PRC-001 — Base rate by product *(frozen — `parity/golden/BR-PRC-001_base_rate.json`)*
*Source:* `LoanCalculator.cs` lines 17–26, `GetBaseRate(string productType)` · *Target layer:* service

| `productType` | Base rate (% APR) |
|---|---|
| `TERM` | 6.50 |
| `LOC` | 7.25 |
| `EQUIP` | 6.90 |
| anything else | throws — BR-PRC-007 |

Exact, case-sensitive string match. Rates last reviewed 2014-06-30 (pricing committee memo, code comment line 16).

### BR-PRC-002 — Risk spread by credit score *(frozen — `BR-PRC-002_risk_spread.json`)*
*Source:* `LoanCalculator.cs` lines 28–35, `GetRiskSpread(int creditScore)` · *Target layer:* service

Evaluated top-down, first match wins; all bounds **inclusive** on the lower edge:

| Condition | Spread (pp) |
|---|---|
| `creditScore >= 760` | 0.00 |
| `creditScore >= 720` | 0.35 |
| `creditScore >= 680` | 0.85 |
| `creditScore >= 640` | 1.60 |
| otherwise (`<= 639`) | 2.75 |

No upper bound or sanity check: score 850 → 0.00, score 300 → 2.75, score −5 → 2.75.

### BR-PRC-003 — LTV adjustment *(frozen — `BR-PRC-003_ltv_adjustment.json`)*
*Source:* `LoanCalculator.cs` lines 37–43, `GetLtvAdjustment(decimal ltv)` · *Target layer:* service

LTV is a **ratio in 0..1**, not a percentage. First match wins; upper edges **inclusive**:

| Condition | Adjustment (pp) |
|---|---|
| `ltv <= 0.60` | −0.15 |
| `ltv <= 0.75` | 0.00 |
| `ltv <= 0.85` | +0.40 |
| otherwise (`> 0.85`) | +0.90 |

Zero and negative LTV fall in the first band (−0.15); LTV > 1 falls in the last (+0.90).

### BR-PRC-004 — Relationship discount *(frozen — `BR-PRC-004_relationship_discount.json`)*
*Source:* `LoanCalculator.cs` lines 45–50, `GetRelationshipDiscount(decimal depositBalance)` · *Target layer:* service

| Condition | Discount (pp, subtracted) |
|---|---|
| `depositBalance >= 250000` | 0.25 |
| `depositBalance >= 100000` | 0.10 |
| otherwise | 0.00 |

Boundaries are inclusive: exactly $100,000.00 → 0.10; $99,999.99 → 0.00; exactly $250,000.00 → 0.25.

### BR-PRC-005 — Priced rate *(frozen — `BR-PRC-005_priced_rate.json`)*
*Source:* `LoanCalculator.cs` lines 52–61, `PriceRate(productType, creditScore, ltv, depositBalance)` · *Target layer:* service

```csharp
rate = GetBaseRate(productType) + GetRiskSpread(creditScore) + GetLtvAdjustment(ltv) - GetRelationshipDiscount(depositBalance);
if (rate < RateFloor)   rate = RateFloor;     // 4.00
if (rate > RateCeiling) rate = RateCeiling;   // 12.50
return Math.Round(rate, 2, MidpointRounding.AwayFromZero);
```

Order is contractual: **sum → clamp to [4.00, 12.50] → round to 2 decimals away-from-zero**.
(Because all inputs are 2dp decimals, the rounding is a no-op today; it must still be applied so
that any future component change rounds identically.) The floor and ceiling are inclusive
targets — a computed 3.10 becomes exactly 4.00, a computed 13.40 becomes exactly 12.50.
All arithmetic is `decimal` (no binary floating point).

### BR-PRC-006 — Origination fee *(frozen — `BR-PRC-006_origination_fee.json`)*
*Source:* `LoanCalculator.cs` lines 63–85, `CalcOriginationFee(decimal amount, string productType)` · *Target layer:* service

| Product | Percent of amount | Rounding | Floor | Cap |
|---|---|---|---|---|
| `TERM` | 1.00% (`0.0100m`) | `Math.Round(_, 2, MidpointRounding.AwayFromZero)` | $500 | **$25,000** |
| `LOC` | 0.75% (`0.0075m`) | same | $350 | *none* |
| `EQUIP` | 1.25% (`0.0125m`) | same | $500 | *none* |
| other | — | — | — | throws (BR-PRC-007) |

Order: compute percentage → round to 2dp away-from-zero → apply floor → apply cap.
Floor/cap comparisons are strict (`fee < 500`, `fee > 25000`), so a fee landing exactly on a
bound is unchanged.

*QUIRK (preserve):* only `TERM` has an upper cap. A $5,000,000 EQUIP loan yields a $62,500 fee
while the same TERM loan is capped at $25,000. Asymmetry is intentional-as-shipped.

### BR-PRC-007 — Unknown product type
*Source:* `LoanCalculator.cs` lines 24 and 81–82 · *Target layer:* service

`GetBaseRate` and `CalcOriginationFee` both throw
`ArgumentException("Unknown product type: " + productType)` for anything other than the three
known codes. Reachable only programmatically — both UI combo boxes are `DropDownList` restricted
to the three values (BR-UI-010) — but the message is part of the contract.

### BR-PRC-008 — Pricing screen orchestration
*Source:* `src/LendingDesk/Forms/PricingForm.cs` lines 76–102, `btnPrice_Click`
(wired at line 42) · *Target layer:* workflow

One click performs, in order:
1. Parse product (combo), amount, term months, credit score, LTV; deposit balance defaults to 0 when blank (BR-UI-011).
2. `rate = LoanCalculator.PriceRate(product, creditScore, ltv, deposits)` (BR-PRC-005).
3. `fee = LoanCalculator.CalcOriginationFee(amount, product)` (BR-PRC-006).
4. `payment = LoanCalculator.MonthlyPayment(amount, rate, termMonths)` — note the **priced** rate here, unlike BR-ELG-012.
5. Paint the three result labels (BR-UI-003).
6. `grid.DataSource = LoanCalculator.BuildSchedule(amount, rate, termMonths)` (BR-AMT-002).

There is **no eligibility check on this screen** — any amount, term or score can be priced,
including ones the application screen would decline. A `FormatException` anywhere shows the same
validation dialog as BR-ELG-011 (`One or more fields contain invalid numbers.` / `Validation` /
`OK` / `Warning`) and leaves all labels and the grid untouched. Non-format exceptions
(e.g. `termMonths = 0` → BR-AMT-003) are **not** caught here and propagate to the WinForms
unhandled-exception dialog.

---

## 5. Amortization — `BR-AMT-*`

### BR-AMT-001 — Monthly payment *(frozen — `parity/golden/BR-AMT-001_monthly_payment.json`)*
*Source:* `LoanCalculator.cs` lines 87–99, `MonthlyPayment(decimal principal, decimal annualRatePct, int termMonths)` · *Target layer:* service

```csharp
if (termMonths <= 0) throw new ArgumentException("termMonths must be positive");   // BR-AMT-003
if (annualRatePct == 0m)
    return Math.Round(principal / termMonths, 2, MidpointRounding.AwayFromZero);   // zero-rate branch

decimal i   = annualRatePct / 100m / 12m;                       // monthly rate, full decimal precision
decimal pow = (decimal)Math.Pow((double)(1m + i), termMonths);   // <-- double round-trip
decimal payment = principal * i * pow / (pow - 1m);
return Math.Round(payment, 2, MidpointRounding.AwayFromZero);
```

Contract points:
- Periodic rate `i` = annual percentage ÷ 100 ÷ 12, computed in `decimal` and **not** rounded.
- Zero rate is an exact `== 0m` test and takes the straight-line branch `principal / termMonths`.
- Result rounded to 2 decimals, `MidpointRounding.AwayFromZero` (0.005 → 0.01).

*QUIRK (preserve — LEND-4471):* `(1+i)^n` is evaluated as an IEEE-754 `double` and cast back to
`decimal` ("what the original VB6 code did … kept for penny-for-penny compatibility with
historical statements", comment lines 94–95). A target implementation using exact decimal
exponentiation can differ by a cent on some inputs and will fail the golden corpus. The double
round-trip is mandatory behavior.

### BR-AMT-002 — Amortization schedule *(frozen — `parity/golden/BR-AMT-002_amortization_schedule.json`)*
*Source:* `LoanCalculator.cs` lines 101–134, `BuildSchedule(principal, annualRatePct, termMonths)`;
row shape in `AmortizationRow` lines 137–144 · *Target layer:* service

```
payment = MonthlyPayment(principal, annualRatePct, termMonths)     // BR-AMT-001
i       = annualRatePct / 100 / 12
balance = principal
for period = 1 .. termMonths:
    interest        = Math.Round(balance * i, 2, AwayFromZero)      // rounded EVERY period
    principalPortion= payment - interest
    actualPayment   = payment
    if (period == termMonths || principalPortion >= balance):       // final-payment drift absorption
        principalPortion = balance
        actualPayment    = balance + interest
    balance -= principalPortion
    emit { Period       = period,
           Payment      = Math.Round(actualPayment, 2, AwayFromZero),
           Interest     = interest,
           Principal    = Math.Round(principalPortion, 2, AwayFromZero),
           Balance      = Math.Round(balance, 2, AwayFromZero) }
    if (balance <= 0) break                                         // early exit
```

Contract points:
- Interest is rounded per period **before** the principal split; rounding drift accumulates into
  the final row.
- The absorb branch triggers on `period == termMonths` **or** early when
  `principalPortion >= balance` (inclusive `>=`), which makes the last row's payment
  `balance + interest` rather than the level payment.
- The loop terminates early once the balance reaches zero, so a returned schedule can have
  **fewer rows than `termMonths`**; the final row always has `Balance = 0.00`.
- Zero-rate loans: `i = 0`, every `Interest = 0.00`, payment = `principal/term` rounded, with the
  final row absorbing the remainder.
- Property order (`Period, Payment, Interest, Principal, Balance`) defines the pricing grid's
  column order (BR-UI-012).

### BR-AMT-003 — Non-positive term guard
*Source:* `LoanCalculator.cs` line 89 · *Target layer:* service

`MonthlyPayment` throws `ArgumentException("termMonths must be positive")` when
`termMonths <= 0`. `BuildSchedule` inherits the guard through its call to `MonthlyPayment`.
Not caught by the pricing screen (see BR-PRC-008); reachable from the application screen only via
BR-ELG-003, which rejects such terms first.

### BR-AMT-004 — Database-side schedule generation
*Source:* `database/seed/generate_schedules.sql` lines 1–51 (`build_schedule` procedure) · *Target layer:* data/service

Re-implements BR-AMT-001/BR-AMT-002 in PL/SQL for every row of `LOAN`, and additionally sets
due dates:

- `v_i := v_rate / 100 / 12`; zero-rate branch `ROUND(v_principal / v_term, 2)`; otherwise
  `ROUND(v_principal * v_i * POWER(1 + v_i, v_term) / (POWER(1 + v_i, v_term) - 1), 2)` (lines 20–25).
- Identical per-period loop, identical `p = v_term OR v_princ_part >= v_balance` absorb condition,
  identical `EXIT WHEN v_balance <= 0` (lines 28–43).
- **Due date rule:** `DUE_DATE = ADD_MONTHS(FUNDED_DATE, p)` — period 1 falls one month after
  funding; Oracle `ADD_MONTHS` clamps to end-of-month (funded 2021-01-31 → period 1 due
  2021-02-28). This is the *only* date rule in the system; the C# engine produces no dates.
- Oracle `ROUND` is half-away-from-zero, matching `MidpointRounding.AwayFromZero`.

*QUIRK (preserve/verify):* Oracle `POWER` operates on Oracle `NUMBER` (38 significant digits)
while C# uses `double` (BR-AMT-001). The two engines are therefore not guaranteed to agree to the
cent on every input, even though the code is otherwise line-for-line identical. Rows shown by the
Statements screen come from this PL/SQL path; rows shown by the Pricing screen come from the C#
path.

---

## 6. Servicing — `BR-SVC-*`

`BR-SVC-001` and `BR-SVC-002` are the two **composite** servicing rules bound to golden corpus
files; `BR-SVC-003`…`BR-SVC-012` decompose them (and the client-side call contract) into the
individual clauses an implementer needs. Nothing in `BR-SVC-003`…`BR-SVC-010` is additional
behavior — each is one clause of the composite above it.

### BR-SVC-001 — Late fee *(frozen — `parity/golden/BR-SVC-001_late_fee.json`)*
*Source:* `database/plsql/pkg_lending.sql` lines 19–39, `PKG_LENDING.CALC_LATE_FEE(p_payment_amt NUMBER, p_days_late NUMBER) RETURN NUMBER` · *Target layer:* service

The whole function as one contract (clause detail in BR-SVC-003/004/005):

```sql
IF p_days_late <= 10 THEN RETURN 0; END IF;      -- BR-SVC-003, grace inclusive of day 10
v_fee := ROUND(p_payment_amt * 0.05, 2);         -- BR-SVC-004, Oracle ROUND half-away-from-zero
IF    v_fee <  25  THEN v_fee := 25;             -- BR-SVC-005, floor
ELSIF v_fee > 150  THEN v_fee := 150;            -- BR-SVC-005, cap
END IF;
RETURN v_fee;
```

Resulting shape: 0 for `daysLate <= 10` at any amount; otherwise `min(max(round(amount×0.05, 2), 25), 150)`,
i.e. flat $25 up to a $500.00 payment, proportional 5% from $500.00 to $3,000.00, flat $150 above
$3,000.00 — never pro-rated by how late the payment is.

*QUIRK (preserve):* the $25 floor applies to **any** late payment, including `p_payment_amt = 0`,
which is charged $25. The corpus pins day 10 = 0 / day 11 = charged and the 0.00 payment case.

### BR-SVC-002 — Payoff quote *(frozen — `parity/golden/BR-SVC-002_payoff_quote.json`)*
*Source:* `pkg_lending.sql` lines 41–77, `PKG_LENDING.GET_PAYOFF_AMOUNT(p_loan_id NUMBER, p_as_of DATE) RETURN NUMBER` · *Target layer:* service

The whole function as one contract (clause detail in BR-SVC-006…BR-SVC-010):

```
balance  = MIN(PAYMENT_SCHEDULE.BALANCE_AFTER) over rows with DUE_DATE <= p_as_of   -- BR-SVC-006
last_due = MAX(PAYMENT_SCHEDULE.DUE_DATE)     over the same rows                   -- BR-SVC-006
if balance IS NULL: balance = LOAN.PRINCIPAL, last_due = LOAN.FUNDED_DATE           -- BR-SVC-006
accrued  = ROUND(balance * (LOAN.ANNUAL_RATE/100) * (p_as_of - last_due) / 365, 2)  -- BR-SVC-007
if accrued < 0: accrued = 0                                                         -- BR-SVC-008
fees     = NVL(SUM(PAYMENT.LATE_FEE), 0) over ALL payment rows of the loan          -- BR-SVC-009
return ROUND(balance + accrued + fees, 2)                                           -- BR-SVC-010
```

Actual/365 simple interest, never compounded; an unknown `p_loan_id` raises `NO_DATA_FOUND` from
the first `SELECT`. The corpus records this against the **untouched seeded database** only
(`dbState` field on every record): payoff values are only reproducible against
`database/setup-db.sh` output.

*QUIRK (preserve):* schedule-derived (not payment-derived) balance, clamped accrual, and *all*
late fees summed regardless of settlement — see BR-SVC-006/008/009 and §9.7/§9.8.

### BR-SVC-003 — Late fee grace period
*Source:* `database/plsql/pkg_lending.sql` lines 20–28, `PKG_LENDING.CALC_LATE_FEE` · *Target layer:* service

```sql
IF p_days_late <= 10 THEN RETURN 0; END IF;
```

Grace is **inclusive of day 10**: 10 days late → fee 0; 11 days late → fee assessed.
Zero and negative day counts also return 0.

### BR-SVC-004 — Late fee percentage and rounding
*Source:* `pkg_lending.sql` line 30 · *Target layer:* service

`v_fee := ROUND(p_payment_amt * 0.05, 2);` — 5% of the payment amount, Oracle `ROUND`
(half away from zero) to 2 decimals.

### BR-SVC-005 — Late fee floor and cap
*Source:* `pkg_lending.sql` lines 32–36 · *Target layer:* service

```sql
IF v_fee < 25 THEN v_fee := 25; ELSIF v_fee > 150 THEN v_fee := 150; END IF;
```

Floor $25, cap $150, both applied after rounding, comparisons strict. Effective payment range
where the fee is proportional: $500.00 … $3,000.00. Note the `ELSIF`: the branches are exclusive,
which is harmless because floor < cap.
The fee is **not** pro-rated by days late — 11 days and 300 days produce the same fee.

### BR-SVC-006 — Payoff outstanding balance
*Source:* `pkg_lending.sql` lines 43–64, `PKG_LENDING.GET_PAYOFF_AMOUNT(p_loan_id, p_as_of)` · *Target layer:* service

```sql
SELECT L.ANNUAL_RATE INTO v_rate FROM LOAN L WHERE L.LOAN_ID = p_loan_id;      -- NO_DATA_FOUND if loan missing
SELECT MIN(PS.BALANCE_AFTER), MAX(PS.DUE_DATE) INTO v_balance, v_last_due
  FROM PAYMENT_SCHEDULE PS WHERE PS.LOAN_ID = p_loan_id AND PS.DUE_DATE <= p_as_of;
IF v_balance IS NULL THEN                       -- no scheduled period has come due yet
    v_balance  := LOAN.PRINCIPAL;
    v_last_due := LOAN.FUNDED_DATE;
END IF;
```

Semantics: the balance is the **minimum** `BALANCE_AFTER` among periods already due as of
`p_as_of`, and the accrual anchor is the **maximum** such `DUE_DATE`. This equals the scheduled
balance after the most recent due period only because schedule balances decrease monotonically
(BR-AMT-002/BR-AMT-004).

*QUIRK (preserve):* the quote is **schedule-based, not payment-based** — actual payments in
`PAYMENT` (early, partial, missed) do not move the balance. A borrower who has paid nothing is
quoted the same principal as one who is current.
An unknown `p_loan_id` raises `NO_DATA_FOUND`, surfaced by BR-UI-009's error dialog.

### BR-SVC-007 — Accrued interest (actual/365 simple interest)
*Source:* `pkg_lending.sql` line 66 · *Target layer:* service

```sql
v_accrued := ROUND(v_balance * (v_rate / 100) * (p_as_of - v_last_due) / 365, 2);
```

- `v_rate` is `LOAN.ANNUAL_RATE`, a percentage (`NUMBER(6,3)`), divided by 100.
- `(p_as_of - v_last_due)` is Oracle date subtraction in **days** (fractional if either value
  carries a time component; both are stored as dates at midnight here).
- Fixed 365-day year regardless of leap years — actual/365 simple interest, not compounded.
- `ROUND(_, 2)` half away from zero.

### BR-SVC-008 — Non-negative accrual floor
*Source:* `pkg_lending.sql` lines 67–69 · *Target layer:* service

`IF v_accrued < 0 THEN v_accrued := 0; END IF;` — a back-dated `p_as_of` (before the anchor date)
contributes zero interest rather than a credit.

### BR-SVC-009 — Unpaid late fees component
*Source:* `pkg_lending.sql` lines 71–74 · *Target layer:* service

```sql
SELECT NVL(SUM(P.LATE_FEE), 0) INTO v_late_fees FROM PAYMENT P WHERE P.LOAN_ID = p_loan_id;
```

*QUIRK (preserve):* the header comment says "unpaid late fees", but the query sums `LATE_FEE`
over **all** payment rows for the loan with no paid/unpaid flag, no `PAID_DATE <= p_as_of`
filter and no as-of restriction at all. Fees attached to already-settled payments are therefore
charged again in every payoff quote. There is no "late fee paid" column in the schema
(BR-DAT-005), so the stated intent is not even representable today.

### BR-SVC-010 — Payoff total
*Source:* `pkg_lending.sql` line 76 · *Target layer:* service

`RETURN ROUND(v_balance + v_accrued + v_late_fees, 2);` — components are each already rounded;
the total is rounded again (half away from zero).

### BR-SVC-011 — Stored-function invocation contract
*Source:* `src/LendingDesk/Data/OracleDb.cs` lines 54–84 · *Target layer:* service

- `CalcLateFee(decimal paymentAmount, int daysLate)` calls `PKG_LENDING.CALC_LATE_FEE` as a
  `CommandType.StoredProcedure` with a `RETURN_VALUE` `OracleDbType.Decimal` output parameter and
  named binds `p_payment_amt`, `p_days_late`.
- `GetPayoffAmount(int loanId, DateTime asOfDate)` calls `PKG_LENDING.GET_PAYOFF_AMOUNT` with
  binds `p_loan_id` (`Int32`) and `p_as_of` (`Date`).
- Both convert the result with `Convert.ToDecimal(ret.Value.ToString())` — a string round-trip
  through the current culture rather than a direct numeric read. *QUIRK (preserve as a porting
  hazard):* this is culture-sensitive and would misparse on a decimal-comma locale.
- Every call opens and closes its own connection (`OracleDb.Open()`, lines 20–25) using the
  `LendingDb` connection string; a missing entry throws
  `InvalidOperationException("LendingDb connection string missing from app.config")` (line 15).
- Generic helpers: `Query(sql, params)` fills a `DataTable`, `Execute(sql, params)` returns rows
  affected; both set `cmd.BindByName = true`, so all embedded SQL binds by **name**, not position
  (lines 27–52).

### BR-SVC-012 — Payoff "as of" date
*Source:* `src/LendingDesk/Forms/StatementsForm.cs` line 74 · *Target layer:* service/UI

The payoff quote is always taken as of `DateTime.Today` on the **client workstation** (local time
zone, no user-selectable date). The same date is echoed in the label via `ToShortDateString()`
(BR-UI-009).

---

## 7. Declarative data rules — `BR-DAT-*`

All from `database/schema.sql` unless noted. Target layer: **data** (constraints must be
reproduced in the Postgres schema; Oracle `NUMBER(p,s)` maps to `numeric(p,s)`).

### BR-DAT-001 — `BORROWER` (lines 4–12)
| Column | Type | Constraints |
|---|---|---|
| `BORROWER_ID` | `NUMBER(10)` | PRIMARY KEY (no sequence — seeded/assigned externally) |
| `LEGAL_NAME` | `VARCHAR2(200)` | NOT NULL |
| `TAX_ID` | `VARCHAR2(20)` | NOT NULL, **UNIQUE** |
| `CREDIT_SCORE` | `NUMBER(4)` | NOT NULL (no range CHECK — any 4-digit value is accepted) |
| `DEPOSIT_BALANCE` | `NUMBER(14,2)` | DEFAULT 0, NOT NULL |
| `YEARS_IN_BUSINESS` | `NUMBER(3)` | DEFAULT 0, NOT NULL |
| `CREATED_AT` | `DATE` | DEFAULT `SYSDATE`, NOT NULL |

### BR-DAT-002 — `LOAN_APPLICATION` (lines 14–25)
| Column | Type | Constraints |
|---|---|---|
| `APP_ID` | `NUMBER(10)` | PRIMARY KEY |
| `BORROWER_ID` | `NUMBER(10)` | NOT NULL, FK → `BORROWER(BORROWER_ID)` |
| `PRODUCT_TYPE` | `VARCHAR2(10)` | NOT NULL, **`CHECK (PRODUCT_TYPE IN ('TERM','LOC','EQUIP'))`** |
| `AMOUNT` | `NUMBER(14,2)` | NOT NULL (no min/max CHECK — BR-ELG-001/002 are app-side only) |
| `TERM_MONTHS` | `NUMBER(4)` | NOT NULL (no range CHECK) |
| `CREDIT_SCORE` | `NUMBER(4)` | NOT NULL |
| `DTI` | `NUMBER(6,4)` | nullable |
| `LTV` | `NUMBER(6,4)` | nullable |
| `STATUS` | `VARCHAR2(20)` | DEFAULT `'SUBMITTED'`, NOT NULL, **no CHECK** — observed values: `SUBMITTED`, `FUNDED`, `DECLINED` (seed data) |
| `CREATED_AT` | `DATE` | DEFAULT `SYSDATE`, NOT NULL |

### BR-DAT-003 — `LOAN` (lines 27–38)
`LOAN_ID` PK; `APP_ID` nullable FK → `LOAN_APPLICATION(APP_ID)`; `BORROWER_ID` NOT NULL FK;
`PRODUCT_TYPE VARCHAR2(10) NOT NULL` (**no CHECK here**, unlike BR-DAT-002);
`PRINCIPAL NUMBER(14,2) NOT NULL`; **`ANNUAL_RATE NUMBER(6,3) NOT NULL`** (3 decimals — the rate
precision of record, wider than the 2dp BR-PRC-005 produces); `TERM_MONTHS NUMBER(4) NOT NULL`;
`ORIG_FEE NUMBER(12,2) NOT NULL`; `FUNDED_DATE DATE NOT NULL` (anchor for BR-AMT-004 and the
BR-SVC-006 fallback); `STATUS VARCHAR2(20) DEFAULT 'ACTIVE' NOT NULL` (no CHECK).

### BR-DAT-004 — `PAYMENT_SCHEDULE` (lines 40–49)
`LOAN_ID NOT NULL` FK → `LOAN`; `PERIOD_NO NUMBER(4) NOT NULL`;
`CONSTRAINT PK_PAYMENT_SCHEDULE PRIMARY KEY (LOAN_ID, PERIOD_NO)`;
`DUE_DATE DATE NOT NULL`; `PAYMENT_AMT`, `INTEREST_AMT`, `PRINCIPAL_AMT` `NUMBER(12,2) NOT NULL`;
`BALANCE_AFTER NUMBER(14,2) NOT NULL`. One row per amortization period; written only by
BR-AMT-004.

### BR-DAT-005 — `PAYMENT` (lines 51–59)
`PAYMENT_ID NUMBER(10)` PK; `LOAN_ID NOT NULL` FK → `LOAN`; `PERIOD_NO NUMBER(4) NOT NULL`
(**not** a FK to `PAYMENT_SCHEDULE`); `PAID_DATE DATE NOT NULL`; `AMOUNT NUMBER(12,2) NOT NULL`;
`DAYS_LATE NUMBER(4) DEFAULT 0 NOT NULL`; `LATE_FEE NUMBER(10,2) DEFAULT 0 NOT NULL`.
`DAYS_LATE` and `LATE_FEE` are stored values — nothing in the codebase writes them via
BR-SVC-001; the late-fee function is only ever called ad hoc from the Pricing screen.

### BR-DAT-006 — Sequences (lines 61–63)
`SEQ_LOAN_APPLICATION START WITH 1000` (used by BR-DAT-009), `SEQ_LOAN START WITH 5000`,
`SEQ_PAYMENT START WITH 90000`. Default increment 1, no CACHE/ORDER clause.
`SEQ_LOAN` and `SEQ_PAYMENT` are declared but never referenced by application code.

### BR-DAT-007 — Indexes (lines 65–67)
`IX_APP_BORROWER ON LOAN_APPLICATION(BORROWER_ID)`, `IX_LOAN_BORROWER ON LOAN(BORROWER_ID)`,
`IX_PAYMENT_LOAN ON PAYMENT(LOAN_ID)`. No index supports the `UPPER(LEGAL_NAME) LIKE '%…%'`
search of BR-UI-005.

### BR-DAT-008 — Persisted DTI/LTV precision
*Source:* `LoanApplicationForm.cs` lines 179–180; columns from BR-DAT-002 · *Target layer:* service/data

`Math.Round(dti, 4)` and `Math.Round(ltv, 4)` — **default `MidpointRounding.ToEven`**
(banker's rounding), unlike every calculation rule in `LoanCalculator`, which uses
`AwayFromZero`. Stored into `NUMBER(6,4)`, i.e. max 99.9999; a DTI above 100 would raise an
Oracle numeric-overflow error surfaced via BR-ELG-015.

### BR-DAT-009 — Application insert statement
*Source:* `LoanApplicationForm.cs` lines 167–181, `SaveApplication` · *Target layer:* data

```sql
INSERT INTO LOAN_APPLICATION
  (APP_ID, BORROWER_ID, PRODUCT_TYPE, AMOUNT, TERM_MONTHS, CREDIT_SCORE, DTI, LTV, STATUS, CREATED_AT)
VALUES
  (SEQ_LOAN_APPLICATION.NEXTVAL, :bid, :prod, :amt, :term, :score, :dti, :ltv, 'SUBMITTED', SYSDATE)
```

- `APP_ID` from the sequence; `STATUS` is the hard-coded literal `'SUBMITTED'` (the column default
  is not relied on); `CREATED_AT` is database `SYSDATE`, not client time.
- Binds by name (BR-SVC-011); `:bid` = `int.Parse(txtBorrowerId.Text)` re-read from the textbox.
- Auto-committed (each `Execute` uses its own connection; no explicit transaction).
- No row is written for declined applications — **declines are not persisted anywhere**, despite
  `DECLINED` existing as a status in seed data.

### BR-DAT-010 — Demo seed corpus
*Source:* `database/seed/seed_data.sql` lines 3–33 · *Target layer:* data

8 borrowers (ids 1–8, scores 631–778, deposits $12,000–$505,000, 3–18 years in business),
7 applications (ids 1–7; statuses FUNDED ×5, DECLINED ×1, SUBMITTED ×1), 5 loans (ids 1–5, rates
6.35–8.30, funded 2020–2023), 5 payments (ids 90001–90005; loan 2 period 2 is 14 days late with a
$150.00 late fee — consistent with the BR-SVC-001/005 cap). `PAYMENT_SCHEDULE` is not seeded
directly; it is generated by BR-AMT-004. Installed by `database/setup-db.sh` in the order
schema → package → seed → schedules.

### BR-DAT-011 — Constraints deliberately absent
*Target layer:* data

The target schema must not silently add these; today they are enforced only in application code
(or not at all): no CHECK on `BORROWER.CREDIT_SCORE` range; no CHECK on any `STATUS` column; no
CHECK on `LOAN_APPLICATION.AMOUNT`/`TERM_MONTHS` (BR-ELG-001/002/003 are app-side only); no CHECK
on `LOAN.PRODUCT_TYPE`; no FK from `PAYMENT.PERIOD_NO`/`LOAN_ID` to `PAYMENT_SCHEDULE`; no
uniqueness on `PAYMENT(LOAN_ID, PERIOD_NO)`; no audit/updated-at columns anywhere.

---

## 8. User-visible behavior — `BR-UI-*`

### BR-UI-001 — Main form
*Source:* `src/LendingDesk/Forms/MainForm.cs` lines 9–64 · *Target layer:* UI

- Window title: `Contoso Commercial Lending Desk v3.8.2`; size 560×420; centered on screen.
- Header label: `Contoso Bank — Commercial Lending Desk` (em dash), Microsoft Sans Serif 14pt Bold.
- Sub-label (DimGray): `Internal use only.  Direct issues to the Lending Systems team (x4471).`
  (two spaces after the first period).
- Four buttons, 240×36, at y = 110/160/210/260 — captions as rendered:
  `New Loan Application`, `Pricing & Amortization` (source `"Pricing && Amortization"`, `&&` is
  the WinForms escape for a literal ampersand), `Borrower Lookup`, `Statements Export`.
- Status bar docked bottom, 24px, Fixed3D:
  `Connected: PROD (ORCL/lending)   |   User: ` + `Environment.UserName.ToUpperInvariant()`
  (three spaces around the pipe).
  *QUIRK:* `PROD` and `ORCL/lending` are hard-coded string literals — they do **not** reflect the
  `Environment` app setting or the actual connection string (`App.config` points at
  `localhost:1521/FREEPDB1`). The status bar always claims PROD.

### BR-UI-002 — Loan application result panel
*Source:* `LoanApplicationForm.cs` lines 48–51, 143–147, 161–165 · *Target layer:* UI

- Initial text: `Enter application details and press Submit.`
- Approved (`ForeColor = Color.DarkGreen`), exact composition:
  ```
  "APPROVED FOR UNDERWRITING\nDTI: " + dti.ToString("0.000") +
  "   LTV: " + ltv.ToString("0.000") +
  "\nEst. payment at base rate: " + estPayment.ToString("C2")
  ```
  rendering as (three spaces between the DTI and LTV segments):
  ```
  APPROVED FOR UNDERWRITING
  DTI: 0.312   LTV: 0.720
  Est. payment at base rate: $6,851.30
  ```
- Declined (`ForeColor = Color.Firebrick`): `"DECLINED\n" + reason`, where *reason* is one of the
  eight verbatim strings in BR-ELG-001…BR-ELG-008.
- `C2` is the current-culture currency format (2 decimals, thousands separators, culture symbol);
  `0.000` always renders exactly 3 decimals. Every eligibility corpus record names its culture
  (`"culture": "en-US"`), which is what makes `C2` render as `$1,956.61`; a target rendering these
  strings under another culture will not match the corpus.
- The panel is a single bordered `Label` (`BorderStyle.FixedSingle`), 460×90, never cleared
  between submissions — a failed parse or unexpected error leaves the previous verdict on screen.

### BR-UI-003 — Pricing result labels
*Source:* `PricingForm.cs` lines 91–93 · *Target layer:* UI

| Label | Exact composition | Example |
|---|---|---|
| Rate (bold, 10pt) | `"Rate: " + rate.ToString("0.00") + " %"` | `Rate: 7.85 %` (space before `%`) |
| Origination fee | `"Origination fee: " + fee.ToString("C2")` | `Origination fee: $4,500.00` |
| Monthly payment | `"Monthly payment: " + payment.ToString("C2")` | `Monthly payment: $6,851.30` |

All three are repainted together on every successful `Price Loan` click and are left untouched on
a parse failure.

### BR-UI-004 — Late fee result and failure dialog
*Source:* `PricingForm.cs` lines 104–118, `btnLateFee_Click` (wired line 54) · *Target layer:* UI

- Label: `"Late fee: " + fee.ToString("C2")`, e.g. `Late fee: $150.00`.
- `catch (Exception ex)` → message box: text `"Late fee lookup failed: " + ex.Message`,
  caption `Error`, buttons `OK`, icon `Error`. This catches **everything**, including
  `FormatException` from the two textbox parses and any Oracle error.
- See BR-UI-013 for the input-source quirk.

### BR-UI-005 — Borrower search
*Source:* `BorrowerLookupForm.cs` lines 41–52, `btnSearch_Click` (wired line 25) · *Target layer:* service/data

```csharp
var term = "%" + txtSearch.Text.Trim().ToUpperInvariant() + "%";
```
```sql
SELECT B.BORROWER_ID, B.LEGAL_NAME, B.TAX_ID, B.CREDIT_SCORE, B.DEPOSIT_BALANCE,
       B.YEARS_IN_BUSINESS,
       (SELECT COUNT(*) FROM LOAN L WHERE L.BORROWER_ID = B.BORROWER_ID) AS ACTIVE_LOANS
FROM BORROWER B
WHERE UPPER(B.LEGAL_NAME) LIKE :term OR B.TAX_ID LIKE :term
ORDER BY B.LEGAL_NAME
```

- One bind (`:term`) used twice; leading/trailing whitespace trimmed; wrapped in `%` on both
  sides, so it is an unanchored substring match.
- Name match is case-insensitive via `UPPER()` on both sides; **tax id is compared raw**, without
  `UPPER()` — harmless for numeric ids, significant for any alphabetic id.
- An empty search box produces `'%%'` and returns **all** borrowers.
- User-typed `%` and `_` are not escaped and act as wildcards.
- Result columns and their order are the grid's columns (auto-generated, headers are the raw SQL
  aliases: `BORROWER_ID`, `LEGAL_NAME`, `TAX_ID`, `CREDIT_SCORE`, `DEPOSIT_BALANCE`,
  `YEARS_IN_BUSINESS`, `ACTIVE_LOANS`). Grid is read-only, full-row select, no new-row.
- *QUIRK:* `ACTIVE_LOANS` counts **every** `LOAN` row for the borrower regardless of
  `LOAN.STATUS`; a paid-off or cancelled loan still counts as active.
- Sorted by legal name ascending (Oracle default collation).

### BR-UI-006 — Pre-qualification label
*Source:* `BorrowerLookupForm.cs` line 70 · *Target layer:* UI

`"Pre-qualified products: " + prequal` where *prequal* is one of the four BR-PQL-001 strings,
e.g. `Pre-qualified products: TERM, LOC, EQUIP`. Rendered in a bordered
(`BorderStyle.FixedSingle`) 700×50 label below the grid; empty string on error (BR-PQL-002).

### BR-UI-007 — Load schedule
*Source:* `src/LendingDesk/Forms/StatementsForm.cs` lines 45–51, `btnLoad_Click` (wired line 27) · *Target layer:* data/UI

```sql
SELECT PERIOD_NO, DUE_DATE, PAYMENT_AMT, INTEREST_AMT, PRINCIPAL_AMT, BALANCE_AFTER
FROM PAYMENT_SCHEDULE WHERE LOAN_ID = :id ORDER BY PERIOD_NO
```

`:id = int.Parse(txtLoanId.Text)` — **uncaught**: a non-numeric loan id throws
`FormatException` to the WinForms unhandled-exception handler. An unknown loan id simply yields an
empty grid with no message. Columns display raw Oracle values with default .NET formatting
(dates in short-date form, numbers unformatted).

### BR-UI-008 — CSV export
*Source:* `StatementsForm.cs` lines 53–68, `btnExport_Click` (wired line 29) · *Target layer:* UI

- Guard: if `grid.DataSource == null`, message box `Load a schedule first.` (default caption/OK)
  and return.
- Fixed header line, verbatim, CRLF-terminated:
  `PERIOD_NO,DUE_DATE,PAYMENT_AMT,INTEREST_AMT,PRINCIPAL_AMT,BALANCE_AFTER\r\n`
- One line per grid row, cells joined with `,` and terminated with `\r\n`; values are
  `row.Cells[c].Value.ToString()` (current-culture formatting). No quoting, no escaping, no
  embedded-delimiter or newline handling — a value containing a comma would corrupt the file.
- Destination: `Path.Combine(Path.GetTempPath(), "loan_" + txtLoanId.Text + "_schedule.csv")`,
  e.g. `C:\Users\<user>\AppData\Local\Temp\loan_2_schedule.csv`. The raw textbox text is used in
  the file name, not the parsed id. Existing files are overwritten silently.
- Completion dialog: text `"Exported to " + path`, caption `Export complete`.
- *QUIRK:* exports go to the OS temp directory; the `StatementExportPath` app setting
  (`C:\LendingDesk\Exports`) is never read (BR-UI-015).

### BR-UI-009 — Payoff quote label
*Source:* `StatementsForm.cs` lines 70–81, `btnPayoff_Click` (wired line 31) · *Target layer:* UI

- On success: `"Payoff as of " + DateTime.Today.ToShortDateString() + ": " + payoff.ToString("C2")`,
  e.g. `Payoff as of 9/23/2026: $431,882.17`. Bold, Microsoft Sans Serif 10pt.
- `catch (Exception ex)` → message box, text `"Payoff lookup failed: " + ex.Message`, caption
  `Error`, `OK`, icon `Error`. Covers the `int.Parse` of the loan id and every Oracle error
  (including `NO_DATA_FOUND` for an unknown loan, BR-SVC-006).

### BR-UI-010 — Product selector
*Source:* `LoanApplicationForm.cs` lines 31–33; `PricingForm.cs` lines 31–33 · *Target layer:* UI

Both screens use `ComboBoxStyle.DropDownList` (no free text) with items in this order:
`TERM`, `LOC`, `EQUIP`, and `SelectedIndex = 0` — **TERM is the default** on both screens. This is
what makes BR-PRC-007 unreachable from the UI.

### BR-UI-011 — Blank deposit balance means zero
*Source:* `PricingForm.cs` line 85 · *Target layer:* service

`decimal deposits = string.IsNullOrWhiteSpace(txtDeposits.Text) ? 0m : decimal.Parse(txtDeposits.Text);`
— an empty or whitespace-only deposit box is treated as $0 (no relationship discount). Every
other pricing field is parsed strictly and raises the validation dialog when blank.

### BR-UI-012 — Amortization grid shape
*Source:* `PricingForm.cs` lines 58–63, 95; `LoanCalculator.AmortizationRow` lines 137–144 · *Target layer:* UI

The grid is bound directly to `List<AmortizationRow>`, so its columns are auto-generated from the
public property declaration order: `Period`, `Payment`, `Interest`, `Principal`, `Balance`, with
those exact header texts. Read-only, no add-row, anchored to all four edges. Values render with
default `decimal.ToString()` (no currency symbol, no thousands separators) — deliberately unlike
the `C2` result labels of BR-UI-003.

### BR-UI-013 — "Late Fee (DB)" reuses the Loan Amount box *(LEND-5102)*
*Source:* `PricingForm.cs` line 108 · *Target layer:* UI

```csharp
decimal payment = decimal.Parse(txtAmount.Text); // yes, reuses amount box; known quirk LEND-5102
```

The late-fee calculation is fed the **Loan Amount** field, not the monthly payment, so the
displayed fee is the BR-SVC-001 result for the whole loan amount — which for any amount
≥ $3,000 is always the $150 cap. Users compensate by temporarily typing the payment amount into
the Loan Amount box. Documented in `docs/golden/screen-inventory.json` (`knownQuirks` of the
pricing screen). **Preserve in the parity build; fix only under a separate change request.**

### BR-UI-014 — Navigation model
*Source:* `MainForm.cs` lines 33, 36, 39, 42; `Program.cs` lines 9–15 · *Target layer:* UI

Single-instance desktop app (`[STAThread] Application.Run(new MainForm())`, visual styles
enabled). Each button opens its screen with `.ShowDialog(this)` — **modal**, owned by the main
form, centered on the parent (`FormStartPosition.CenterParent`). Only one screen can be open at a
time and no state is shared between screens (e.g. a borrower selected in Lookup does not
pre-fill the application screen).

### BR-UI-015 — Configuration surface
*Source:* `src/LendingDesk/App.config` lines 3–11; `OracleDb.cs` lines 10–18 · *Target layer:* UI/config

| Key | Value | Consumed by |
|---|---|---|
| connection string `LendingDb` | `User Id=lending;Password=lending_pw_2014;Data Source=localhost:1521/FREEPDB1`, provider `Oracle.ManagedDataAccess.Client` | `OracleDb.ConnectionString` — the only config actually read |
| appSetting `Environment` | `PROD` | **never read** (status bar hard-codes PROD, BR-UI-001) |
| appSetting `StatementExportPath` | `C:\LendingDesk\Exports` | **never read** (export uses temp path, BR-UI-008) |

There are no configurable business thresholds: every rate, band, limit, fee, floor and cap in
this document is a compiled-in literal (C#) or a literal inside the PL/SQL package. Changing any
threshold today requires a code deployment. Credentials are stored in plaintext in `App.config`.

---

## 9. Duplicated and conflicting rules across sources

These are the divergences a single-source-of-truth service layer must reconcile **explicitly**
(a decision is required for each; none may be resolved silently during the port).

### 9.1 Pre-qualification vs. eligibility minimum score — *LEND-3987*
`BorrowerLookupForm.cs` lines 62–68 vs. `LoanApplicationForm.cs` lines 102–110. The lookup
screen's thresholds were copied by hand in 2016 and never re-synced:

| Product | Advertised by BR-PQL-001 from score | Actually approved by BR-ELG-004 from score | Effect |
|---|---|---|---|
| TERM | 660 | 640 | scores 640–659 are told "not pre-qualified for TERM" but would be approved |
| LOC | 660 | 660 | consistent |
| EQUIP | 620 | 620 | consistent |
| "None" band | < 620 | EQUIP allowed from 620 | consistent at the edge |

Additional divergence: BR-PQL-001 is score-only, while BR-ELG-004 is one of eight ordered checks —
a pre-qualified borrower can still be declined for amount, term, DTI, LTV or operating history.

### 9.2 Two implementations of the same amortization math
`Core/LoanCalculator.cs` (`MonthlyPayment` / `BuildSchedule`, BR-AMT-001/002, C# `decimal` +
`double` `Math.Pow`) and `database/seed/generate_schedules.sql` (BR-AMT-004, Oracle `NUMBER` +
`POWER`). Same algorithm, same rounding intent, two numeric engines. The Pricing screen shows the
C# result; the Statements screen shows the persisted PL/SQL result for the *same* loan. Any
cent-level disagreement is invisible today because the two screens are never compared side by
side.

### 9.3 Rate used for the eligibility payment vs. the offered rate
BR-ELG-012 prices the DTI test payment at the **base** rate (BR-PRC-001); BR-PRC-008 quotes the
customer the **priced** rate (BR-PRC-005, base + spread + LTV adj − discount, clamped). A
borrower can pass DTI at 6.50% and be funded at 9.25%.

### 9.4 Two rounding conventions
Every calculation in `LoanCalculator` uses `MidpointRounding.AwayFromZero`; the persistence path
for DTI/LTV (BR-DAT-008, `Math.Round(x, 4)`) uses the .NET default `ToEven` (banker's rounding).
Oracle `ROUND` (BR-SVC-004/007/010, BR-AMT-004) is half-away-from-zero, i.e. it matches the
calculation convention but not the persistence convention.

### 9.5 Product-type validity is enforced in three places, inconsistently
The combo boxes (BR-UI-010) restrict input to three values; `LoanCalculator` throws on anything
else (BR-PRC-007); `LOAN_APPLICATION` has a `CHECK` constraint (BR-DAT-002) but `LOAN` does not
(BR-DAT-003). The fall-through branches in BR-ELG-003 / BR-ELG-004 / BR-ELG-007 silently treat an
unknown product as LOC-like (36 months), TERM-like (score 640) and LOC-like (LTV 0.80)
respectively — three different defaults for the same unknown input.

### 9.6 Late fee: computed on demand vs. stored
`PKG_LENDING.CALC_LATE_FEE` (BR-SVC-001) is invoked only from the Pricing screen's
ad-hoc button (BR-UI-004/BR-UI-013). The `PAYMENT.LATE_FEE` column (BR-DAT-005) that the payoff
quote actually sums (BR-SVC-009) is populated by some process outside this repository. The
function and the stored column can therefore disagree, and no code reconciles them.

### 9.7 "Unpaid" late fees are not filtered
BR-SVC-009: the payoff comment promises unpaid fees; the SQL sums all of them, and the schema has
no way to mark a fee as paid (BR-DAT-005). Every payoff quote over-states the amount due by the
sum of all previously settled late fees.

### 9.8 Payoff balance ignores actual payments
BR-SVC-006 derives the balance from `PAYMENT_SCHEDULE` (the plan), not from `PAYMENT` (reality).
Prepayments, partial payments and missed payments never change a payoff quote.

### 9.9 Origination fee cap exists only for TERM
BR-PRC-006: TERM is capped at $25,000; LOC and EQUIP have floors but no cap. Whether this is
policy or an omission is an open question for Underwriting — it is preserved as-is.

### 9.10 Environment/config claims vs. reality
BR-UI-001 hard-codes `PROD (ORCL/lending)` in the status bar while `App.config` targets
`localhost:1521/FREEPDB1`; BR-UI-015 lists two app settings that no code reads. Operators cannot
tell from the UI which database they are connected to.

---

## 10. Corpus reconciliation

Verification levels referenced below:

* **L1** — UI/golden-screen artifacts: `docs/golden/screen-inventory.json` and
  `docs/golden/*.png` (control inventory, labels, known quirks).
* **L2** — executable golden corpus: `parity/golden/*.json`, generated by
  `tools/ParityCorpusGenerator` (pricing/amortization/eligibility/pre-qual from the C# logic,
  servicing by calling the PL/SQL through `Data/OracleDb.cs`). This is the contract the migrated
  **service layer** is tested against.
* **L3** — data checksum baseline: `database/checks/baseline.json` (row counts, per-column sums,
  per-table SHA-256 over the seeded Oracle database), the contract for the **data layer**.

### 10.1 Golden file → catalog rule (every corpus file is claimed)

| Golden file (`parity/golden/`) | Catalog rule | Meaning is |
|---|---|---|
| `BR-ELG-001_amount_minimum.json` | BR-ELG-001 | amount ≥ $25,000 |
| `BR-ELG-002_amount_maximum.json` | BR-ELG-002 | amount ≤ $5,000,000 |
| `BR-ELG-003_term_limits.json` | BR-ELG-003 | term 12..120/84/36 by product |
| `BR-ELG-004_minimum_credit_score.json` | BR-ELG-004 | min score 640/660/620 |
| `BR-ELG-005_dti_cap.json` | BR-ELG-005 | DTI cap 0.40 (LOC) / 0.45 |
| `BR-ELG-006_collateral_required.json` | BR-ELG-006 | collateral > 0 |
| `BR-ELG-007_ltv_cap.json` | BR-ELG-007 | LTV cap 0.90/0.85/0.80 |
| `BR-ELG-008_years_in_business.json` | BR-ELG-008 | LOC needs ≥ 2 years |
| `BR-ELG-009_approval_result.json` | BR-ELG-009 | approval outcome + panel text |
| `BR-PQL-001_prequalification_hint.json` | BR-PQL-001 | pre-qualification bands |
| `BR-PRC-001_base_rate.json` | BR-PRC-001 | base rate by product |
| `BR-PRC-002_risk_spread.json` | BR-PRC-002 | risk spread by score |
| `BR-PRC-003_ltv_adjustment.json` | BR-PRC-003 | LTV rate adjustment |
| `BR-PRC-004_relationship_discount.json` | BR-PRC-004 | deposit relationship discount |
| `BR-PRC-005_priced_rate.json` | BR-PRC-005 | priced rate incl. floor/ceiling |
| `BR-PRC-006_origination_fee.json` | BR-PRC-006 | origination fee |
| `BR-AMT-001_monthly_payment.json` | BR-AMT-001 | annuity monthly payment |
| `BR-AMT-002_amortization_schedule.json` | BR-AMT-002 | schedule + drift absorption |
| `BR-SVC-001_late_fee.json` | BR-SVC-001 (composite; clauses BR-SVC-003/004/005) | late fee end to end |
| `BR-SVC-002_payoff_quote.json` | BR-SVC-002 (composite; clauses BR-SVC-006…010) | payoff quote end to end |

20 files, 20 claiming rules, no orphans in this direction.

Records in the eligibility files also *incidentally* pin rules that own no file: `firedRuleId`
pins the evaluation order (BR-ELG-010), `estimatedPayment` pins the base-rate quirk (BR-ELG-012),
`dti`/`ltv` pin the two formulas (BR-ELG-013/014), and `resultText`/`labelText` pin the
user-visible strings (BR-UI-002, BR-UI-006). Those rules are therefore *covered* even though no
file is named after them; a service-layer implementation that gets them wrong fails the
corresponding corpus file.

### 10.2 Rules with no golden file, by reason

| Reason | Rules |
|---|---|
| Clause of a composite corpus rule (BR-SVC-001) | BR-SVC-003, BR-SVC-004, BR-SVC-005 |
| Clause of a composite corpus rule (BR-SVC-002) | BR-SVC-006, BR-SVC-007, BR-SVC-008, BR-SVC-009, BR-SVC-010 |
| Covered by fields inside another rule's corpus records | BR-ELG-010, BR-ELG-012, BR-ELG-013, BR-ELG-014, BR-DAT-008 (pre-rounding values), BR-UI-002 (strings), BR-UI-006 (string), BR-UI-011 (the `depositBalance = 0` case is in BR-PRC-004) |
| Declarative data constraint — verified by the L3 data checksum baseline | BR-DAT-001 … BR-DAT-006, BR-DAT-009, BR-DAT-010, BR-AMT-004 (its output rows), BR-UI-007 (the rows it reads) |
| UI presentation string / control / navigation — verified at L1 | BR-ELG-011, BR-ELG-015, BR-PQL-002, BR-UI-001, BR-UI-003, BR-UI-004, BR-UI-009, BR-UI-010, BR-UI-012, BR-UI-013, BR-UI-014 |
| Screen orchestration (sequence of already-covered steps) — verified at L1 | BR-PRC-008 |
| Exception contract, not reachable from the UI — needs an L2 unit test (§10.3) | BR-PRC-007, BR-AMT-003 |
| Not a computation: infrastructure, clock, config or a negative statement | BR-SVC-011 (ADO.NET call contract), BR-SVC-012 (`DateTime.Today`), BR-DAT-007 (indexes), BR-DAT-011 (absent constraints), BR-UI-015 (unread config) |
| Query semantics over L3-fixed data — needs an L2 query fixture (§10.3) | BR-UI-005 |
| File-output format — needs an L2 export fixture (§10.3) | BR-UI-008 |

47 rules, every one accounted for; 20 + 47 = 67, the full catalog.

### 10.3 Service-layer rules whose coverage is a gap, not a reason

Everything in the table above is either executed by a corpus file or is not service-layer
behavior — **except** these four, which are service-layer and have no executable check today.
They are the only open items in the reconciliation and are listed here so Gate 1 closes with an
explicit decision rather than a silent hole:

| Rule | Gap | Suggested closure (out of scope for this document) |
|---|---|---|
| BR-PRC-007 | `ArgumentException("Unknown product type: …")` is never exercised | unit test asserting the exact message for `GetBaseRate` and `CalcOriginationFee` |
| BR-AMT-003 | `ArgumentException("termMonths must be positive")` is never exercised | unit test for `MonthlyPayment(_, _, 0)` and a negative term |
| BR-UI-005 | search predicate (`UPPER(name) LIKE`, raw tax id, `%`/`_` unescaped, `ACTIVE_LOANS` counts all statuses) | query fixture: search terms → expected borrower id sets against the seeded DB |
| BR-UI-008 | CSV header/CRLF/no-quoting contract | byte-for-byte expected export file for a known loan id |

BR-SVC-011 is deliberately *not* in this list: the servicing corpus was produced **through**
`Data/OracleDb.cs`, so the string round-trip is exercised end to end whenever the corpus is
regenerated — but it is a porting hazard to re-read, not a rule a Postgres implementation should
reproduce.

---

## 11. Target-layer allocation summary

| Target layer | Rules |
|---|---|
| **Data** (Postgres schema + migrations) | BR-DAT-001 … BR-DAT-011, persistence half of BR-DAT-008/009, BR-AMT-004 (due-date generation) |
| **Service** (.NET 8 — *all* calculations and thresholds) | BR-ELG-001 … BR-ELG-010, BR-ELG-012 … BR-ELG-014, BR-PQL-001, BR-PRC-001 … BR-PRC-007, BR-AMT-001 … BR-AMT-004, BR-SVC-001 … BR-SVC-012, BR-UI-005 (query semantics), BR-UI-011 |
| **Workflow** (orchestration) | BR-ELG-009 (validate → persist → respond), BR-PRC-008 (price → fee → payment → schedule) |
| **UI** (React) | BR-ELG-011/015 (dialogs), BR-PQL-002, BR-UI-001 … BR-UI-004, BR-UI-006 … BR-UI-010, BR-UI-012 … BR-UI-015 |

Parity checkpoints available today: `parity/golden/*.json` (L2) covers the 20 frozen IDs of
§10.1 with explicit boundary inputs at every band edge; `database/checks/baseline.json` (L3)
covers the declarative data rules; `docs/golden/` (L1) covers the screens. The four gaps of
§10.3 are the remaining work before the service layer can be re-implemented test-first.
