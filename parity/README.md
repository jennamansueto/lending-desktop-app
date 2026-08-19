# Parity golden corpus

`parity/golden/*.json` is the **behavioral contract** of the legacy lending desk: for
every business rule, a set of `{ruleId, input, expected}` records captured by
*executing the legacy implementation* — the WinForms/C# code and the Oracle PL/SQL
package — never by hand derivation. The migrated service layer must reproduce these
values exactly, including legacy quirks and rounding.

Everything here is generated. Do not hand-edit the JSON files; change the case
matrices in `tools/ParityCorpusGenerator` and regenerate.

## Regenerating

The corpus is regenerated in one run. The `BR-SVC-*` files call Oracle stored
functions, so the seeded database must be up first.

```bash
# 1. Database prerequisites (required for BR-SVC-001 / BR-SVC-002)
docker compose up -d            # gvenzl/oracle-free:23-slim on localhost:1521/FREEPDB1
./database/setup-db.sh          # schema + PKG_LENDING + seed data (waits for health)

# 2. Build
dotnet build Contoso.Lending.Desktop.sln

# 3. Generate every file (overwrites parity/golden in place)
mono tools/ParityCorpusGenerator/bin/Debug/net472/ParityCorpusGenerator.exe parity/golden
```

On Windows run `tools\ParityCorpusGenerator\bin\Debug\net472\ParityCorpusGenerator.exe parity\golden`
instead of the `mono` invocation.

Connection details come from `tools/ParityCorpusGenerator/App.config`
(`lending` / `lending_pw_2014` on `localhost:1521/FREEPDB1`, pooling disabled), read
through the same `Data.OracleDb` helpers the desktop client uses. The generator only
*reads* the database — it never inserts — so repeated runs leave the seeded schema
untouched.

### Determinism

Running the generator twice produces **byte-identical** files (verified by
regenerating into a second directory and diffing; the `md5sum` of all 20 files
matches). Three things make that true:

* every expected value is computed from the legacy code or from the stored functions
  against the fixed seed data — no timestamps, GUIDs, random or `DateTime.Today`
  inputs are recorded;
* payoff as-of dates are explicit, so nothing depends on the wall clock;
* the generator pins `en-US` (`Program.cs`), the culture of the legacy Windows
  desktops, so the user-visible strings (`"C2"` currency, `"0.000"` DTI/LTV) are
  formatted identically on any host.

Under mono the Oracle managed driver leaves a pool-manager thread that cannot be
joined at shutdown; `Main` therefore ends with `Environment.Exit(0)` after all files
are flushed, so the exit code reflects the generation rather than the driver's
shutdown noise. Output is unaffected.

## Rule ID → file

| Rule ID | File | Records | What it covers |
|---|---|---:|---|
| BR-ELG-001 | `BR-ELG-001_amount_minimum.json` | 18 | $25,000 minimum: 0, 1000, 24999.99, 25000, 25000.01, 100000 × 3 products |
| BR-ELG-002 | `BR-ELG-002_amount_desk_maximum.json` | 12 | $5,000,000 desk limit: 4999999.99, 5000000, 5000000.01, 6000000 × 3 products |
| BR-ELG-003 | `BR-ELG-003_term_limits_by_product.json` | 45 | term 0/1/11/12/13/35/36/37/83/84/85/119/120/121/240 × 3 products (max 120 TERM, 84 EQUIP, 36 LOC) |
| BR-ELG-004 | `BR-ELG-004_minimum_credit_score_by_product.json` | 39 | score 300…850 including 619/620/621, 639/640/641, 659/660/661 × 3 products |
| BR-ELG-005 | `BR-ELG-005_dti_cap.json` | 15 | DTI cap 0.45 (0.40 LOC): no debt, a cent under the cap, exactly at the cap, a cent over, far over — per product |
| BR-ELG-006 | `BR-ELG-006_collateral_value_required.json` | 21 | collateral −1000000, −50000, −0.01, 0, 0.01, 125000, 10000000 × 3 products |
| BR-ELG-007 | `BR-ELG-007_ltv_cap_by_product.json` | 15 | LTV caps 0.90/0.85/0.80: far inside, a cent inside, a cent outside, LTV 1.000, LTV 2.000 |
| BR-ELG-008 | `BR-ELG-008_loc_minimum_years_in_business.json` | 15 | years in business 0/1/2/3/20 × 3 products (rule applies to LOC only) |
| BR-ELG-009 | `BR-ELG-009_eligibility_decision.json` | 18 | one approval per product, a 9-step precedence cascade, 5 multi-failure combinations, and an approval sitting on four boundaries at once |
| BR-PQL-001 | `BR-PQL-001_prequalification_hint.json` | 15 | hint bands ≥660 / ≥640 / ≥620 / else, with 619/620, 639/640, 659/660 boundaries and exact label text |
| BR-PRC-001 | `BR-PRC-001_base_rate.json` | 3 | base rate per product |
| BR-PRC-002 | `BR-PRC-002_risk_spread.json` | 15 | risk spread band edges 640/680/720/760 |
| BR-PRC-003 | `BR-PRC-003_ltv_adjustment.json` | 12 | LTV adjustment band edges 0.60/0.75/0.85 |
| BR-PRC-004 | `BR-PRC-004_relationship_discount.json` | 8 | deposit balance band edges 100k/250k |
| BR-PRC-005 | `BR-PRC-005_priced_rate.json` | 180 | product × score × LTV × deposit matrix, incl. floor 4.00 / ceiling 12.50 |
| BR-PRC-006 | `BR-PRC-006_origination_fee.json` | 30 | fee rate, per-product minimum, TERM $25,000 cap |
| BR-AMT-001 | `BR-AMT-001_monthly_payment.json` | 125 | annuity payment across amount × rate × term, including the 0% branch |
| BR-AMT-002 | `BR-AMT-002_amortization_schedule.json` | 11 | full schedules: 5 production-scale loans plus 6 cases that terminate early via `principalPortion >= balance` |
| BR-SVC-001 | `BR-SVC-001_late_fee.json` | 25 | `PKG_LENDING.CALC_LATE_FEE`: grace boundary and 5% / $25 minimum / $150 cap bands |
| BR-SVC-002 | `BR-SVC-002_payoff_quote.json` | 12 | `PKG_LENDING.GET_PAYOFF_AMOUNT`: funded-date fallback, mid-schedule, on-due-date, unpaid late fees, zero-floored accrual |

BR-UI-* (screen behaviour/formatting) and BR-DAT-* (in-database declarative rules) are
not part of this corpus; they are covered by `docs/` and `database/checks/`
respectively. Where a user-visible string belongs to a rule captured here it is
recorded anyway (`resultText`, `labelText`) so the migrated UI has an exact target.

## Record shape

Pricing and BR-AMT records keep their original shape: `ruleId`, `input`, `expected`
(a scalar, or the list of amortization rows).

Eligibility, pre-qualification and servicing records add a human-readable
`description` and a `sourceRef` pointing at the legacy `file:line` range the case
exercises:

```json
{
  "ruleId": "BR-ELG-007",
  "description": "EQUIP: LTV just outside the 0.85 cap",
  "input": { "product": "EQUIP", "amount": 100000.0, "termMonths": 60, "annualIncome": 20000000.0,
             "monthlyDebt": 0.0, "creditScore": 800, "collateralValue": 117647.05, "yearsInBusiness": 20 },
  "expected": {
    "decision": "DECLINED",
    "resultText": "DECLINED\nLTV 0.850 exceeds maximum 0.85 for EQUIP.",
    "declineReason": "LTV 0.850 exceeds maximum 0.85 for EQUIP.",
    "firedRuleId": "BR-ELG-007",
    "dti": 0.001185246, "dtiDisplay": "0.001",
    "ltv": 0.8500000637500048, "ltvDisplay": "0.850",
    "estPayment": 1975.41, "estPaymentDisplay": "$1,975.41",
    "resultLabelColor": "Firebrick"
  },
  "sourceRef": "src/LendingDesk/Forms/LoanApplicationForm.cs:128-134"
}
```

* `resultText` is the exact string the legacy result label shows, including the `\n`
  and the number formatting (`"0.000"` DTI/LTV, `"0.00"` caps, `"C2"` payment).
* `firedRuleId` is the rule that actually decided the case. Because the legacy rules
  are evaluated in source order with an early return, a record in one file may fire a
  *later* rule (e.g. `collateralValue = 0.01` in the BR-ELG-006 file survives the
  collateral check and then fails BR-ELG-007). That ordering is itself part of
  BR-ELG-009 and must be preserved.
* `dti`/`ltv`/`estPayment` are unrounded so the migration can compare intermediate
  values, and are `null` when the decision short-circuited before they were computed.
* `BR-SVC-002` records also carry a `dbContext` block (principal, rate, funded date,
  balance basis, accrual start date, unpaid late fees) — the seeded state the stored
  function read, so a value can be re-derived and explained without the database.

## How each family is executed

| Family | Executed code |
|---|---|
| BR-PRC-*, BR-AMT-* | `Core.LoanCalculator` directly — the same static methods `PricingForm` calls |
| BR-ELG-* | `EligibilityRules.Evaluate`, a verbatim mirror of `LoanApplicationForm.btnSubmit_Click`, calling the same `LoanCalculator` members for the DTI payment estimate |
| BR-PQL-001 | `PrequalRules.Evaluate`, a verbatim mirror of `BorrowerLookupForm.grid_SelectionChanged` |
| BR-SVC-* | `PKG_LENDING.CALC_LATE_FEE` / `PKG_LENDING.GET_PAYOFF_AMOUNT` in Oracle, via `Data.OracleDb` |

### Why eligibility is mirrored rather than driven through the form

`LoanApplicationForm.btnSubmit_Click` interleaves the rules with WinForms controls,
`MessageBox` chrome and an `INSERT INTO LOAN_APPLICATION`, so it cannot be driven
headlessly without altering behaviour (an approval would need a live borrower row and
would mutate the database on every run, breaking determinism). Instead
`tools/ParityCorpusGenerator/EligibilityRules.cs` copies every comparison, message
string and format specifier character-for-character, in the same order, and cites the
`file:line` range of each block it mirrors; the same citation is emitted as
`sourceRef` on every record. Any edit to the form must be reflected there, and the
citations exist so a reviewer can diff the two side by side.

Not mirrored (side effects, other rule families): the `SaveApplication` insert
(`LoanApplicationForm.cs:167-181`, BR-DAT-*) and the `MessageBox`/label chrome
(BR-UI-*), except that the label colour of each branch is recorded for reference.

## Legacy quirks pinned by this corpus

| Quirk | Where | Pinned by |
|---|---|---|
| `(decimal)Math.Pow((double)(1+i), n)` — VB6 double round-trip in the annuity formula | `LoanCalculator.cs:96` | BR-AMT-001, BR-AMT-002, and the DTI estimate in every BR-ELG record |
| `MidpointRounding.AwayFromZero` at 2 decimals on payment, interest, principal, balance, rate and fee | `LoanCalculator.cs` | BR-PRC-005/006, BR-AMT-001/002 |
| Final payment absorbs rounding drift; `principalPortion >= balance` ends the schedule early; `balance <= 0` breaks the loop | `LoanCalculator.cs:114-131` | the 6 small-principal BR-AMT-002 cases (they are far below the $25,000 eligibility minimum on purpose — the calculator has no such floor, and the branch is only reachable when accumulated round-up drift exceeds one payment) |
| LEND-3987 — pre-qualification thresholds are a hand-copy of the application screen's per-product minimums ("keep in sync manually"), so the two must be pinned separately | `BorrowerLookupForm.cs:60-70` | BR-PQL-001 (bands 660/640/620) alongside BR-ELG-004 (TERM 640 / LOC 660 / EQUIP 620) — the migration must reproduce both independently, not unify them |
| LEND-5102 — the late-fee button reuses the loan-amount textbox as the payment amount | `PricingForm.cs:108` | BR-SVC-001 `labelText`, whose payment amount is whatever sits in the amount box |
| Oracle `ROUND` is half-away-from-zero, not banker's rounding | `pkg_lending.sql:30` | BR-SVC-001 cases 550.10 → 27.51 and 1000.10 → 50.01 |
| A negative or zero payment amount still yields the $25 minimum late fee | `pkg_lending.sql:32-33` | BR-SVC-001 cases 0 and −1000 |
| Payoff uses `MIN(BALANCE_AFTER)`/`MAX(DUE_DATE)` for due dates ≤ as-of, falls back to principal/funded date, floors accrued interest at 0, and adds **all** `PAYMENT.LATE_FEE` rows regardless of whether they were paid | `pkg_lending.sql:55-76` | BR-SVC-002 fallback, on-due-date, zero-floor and late-fee cases |
| Rule evaluation order with early return, so the first failing rule alone is reported | `LoanApplicationForm.cs:82-141` | BR-ELG-009 cascade and multi-failure records |

None of these are fixed or "corrected" anywhere in the generator; the corpus exists to
force the migration to reproduce them.
