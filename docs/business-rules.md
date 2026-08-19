# Business Rule Catalog — Contoso Commercial Lending Desk (Legacy)

Phase 1 deliverable of the modernization program. This catalog inventories **every business rule** in the legacy .NET Framework 4.7.2 WinForms client and the Oracle PL/SQL packages, so the migrated 4-layer architecture (Postgres / .NET 8 services / Temporal / React) can reproduce behavior exactly.

Rule IDs are aligned with the parity corpus files under `parity/golden/` where they exist (BR-PRC-001…006, BR-AMT-001…002). Eligibility (BR-ELG) and servicing (BR-SVC) rules do not yet have parity corpus files — see [Migration risks](#migration-risks).

**Rounding is load-bearing.** Every monetary rounding call site is noted explicitly. C# uses `Math.Round(x, 2, MidpointRounding.AwayFromZero)`; Oracle `ROUND(x, 2)` also rounds half-away-from-zero, so the two are equivalent for positive values — but the target platform must preserve this (e.g. .NET's default `Math.Round` is banker's rounding and would NOT be equivalent). See ticket LEND-4471: rounding changes require Finance sign-off.

## Summary table

| Rule ID | Area | Rule | Source | Parity corpus |
|---|---|---|---|---|
| [BR-ELG-001](#br-elg-001--loan-amount-limits) | Eligibility | Loan amount limits ($25,000–$5,000,000) | `src/LendingDesk/Forms/LoanApplicationForm.cs` L82–92 | — |
| [BR-ELG-002](#br-elg-002--term-limits-by-product) | Eligibility | Term limits by product (12 to 120/84/36 months) | `LoanApplicationForm.cs` L94–100 | — |
| [BR-ELG-003](#br-elg-003--minimum-credit-score-by-product) | Eligibility | Minimum credit score by product (640/660/620) | `LoanApplicationForm.cs` L102–110 | — |
| [BR-ELG-004](#br-elg-004--debt-to-income-cap) | Eligibility | DTI cap (0.40 LOC / 0.45 others), computed at base rate | `LoanApplicationForm.cs` L112–120 | — |
| [BR-ELG-005](#br-elg-005--loan-to-value-cap) | Eligibility | LTV cap by product (0.90/0.85/0.80) + collateral required | `LoanApplicationForm.cs` L122–134 | — |
| [BR-ELG-006](#br-elg-006--operating-history-loc-only) | Eligibility | LOC requires ≥ 2 years in business | `LoanApplicationForm.cs` L136–141 | — |
| [BR-ELG-007](#br-elg-007--pre-qualification-hint-duplicate) | Eligibility | Pre-qualification hint by credit score (**duplicate of BR-ELG-003**) | `src/LendingDesk/Forms/BorrowerLookupForm.cs` L60–70 | — |
| [BR-PRC-001](#br-prc-001--base-rate-by-product) | Pricing | Base rate by product (6.50/7.25/6.90%) | `src/LendingDesk/Core/LoanCalculator.cs` L17–26 | `BR-PRC-001_base_rate.json` |
| [BR-PRC-002](#br-prc-002--risk-spread-by-credit-score) | Pricing | Risk spread by credit score band | `LoanCalculator.cs` L28–35 | `BR-PRC-002_risk_spread.json` |
| [BR-PRC-003](#br-prc-003--ltv-adjustment) | Pricing | LTV adjustment bands | `LoanCalculator.cs` L37–43 | `BR-PRC-003_ltv_adjustment.json` |
| [BR-PRC-004](#br-prc-004--relationship-discount) | Pricing | Relationship discount by deposit balance | `LoanCalculator.cs` L45–50 | `BR-PRC-004_relationship_discount.json` |
| [BR-PRC-005](#br-prc-005--priced-rate-composition--floorceiling) | Pricing | Priced rate = base + spread + LTV adj − discount, floored/capped | `LoanCalculator.cs` L13–14, L52–61 | `BR-PRC-005_priced_rate.json` |
| [BR-PRC-006](#br-prc-006--origination-fee) | Pricing | Origination fee by product (bps + min/cap) | `LoanCalculator.cs` L63–85 | `BR-PRC-006_origination_fee.json` |
| [BR-AMT-001](#br-amt-001--monthly-payment-annuity) | Amortization | Annuity monthly payment (double-precision `pow`) | `LoanCalculator.cs` L87–99 | `BR-AMT-001_monthly_payment.json` |
| [BR-AMT-002](#br-amt-002--amortization-schedule) | Amortization | Full schedule; per-period rounding; final payment absorbs drift (**duplicated in PL/SQL**) | `LoanCalculator.cs` L101–134; `database/seed/generate_schedules.sql` L1–51 | `BR-AMT-002_amortization_schedule.json` |
| [BR-SVC-001](#br-svc-001--late-fee) | Servicing | Late fee: 10-day grace, 5% of payment, min $25, cap $150 | `database/plsql/pkg_lending.sql` `PKG_LENDING.CALC_LATE_FEE` (L20–39) | — |
| [BR-SVC-002](#br-svc-002--payoff-quote) | Servicing | Payoff = balance + actual/365 accrued interest + unpaid late fees | `pkg_lending.sql` `PKG_LENDING.GET_PAYOFF_AMOUNT` (L43–77) | — |

---

## Eligibility rules

All eligibility rules live in the `btnSubmit_Click` handler of `src/LendingDesk/Forms/LoanApplicationForm.cs` (L69–159) and are evaluated **in order**; the first failing rule declines the application and short-circuits the rest. A code comment (L67–68) notes the numbers were transcribed from the 2011 credit policy binder and are owned by Underwriting. On pass, the application is saved with `STATUS='SUBMITTED'` and DTI/LTV rounded to 4 decimals (`Math.Round(x, 4)`, default banker's rounding — see Migration risks) at L179–180.

### BR-ELG-001 — Loan amount limits

- **Description:** Loan amount must be at least $25,000 and no more than $5,000,000 (desk limit; above that refer to Credit Committee).
- **Inputs:** `amount` (decimal, $).
- **Outputs:** Decline with reason, or continue.
- **Logic:** Decline if `amount < 25000`; decline if `amount > 5000000`.
- **Edge cases / boundaries:** `amount = 25000` passes; `amount = 5000000` passes; `24999.99` and `5000000.01` decline.
- **Source:** `src/LendingDesk/Forms/LoanApplicationForm.cs` L82–92.
- **Rounding:** None.

### BR-ELG-002 — Term limits by product

- **Description:** Term must be between 12 months and a product-specific maximum.
- **Inputs:** `termMonths` (int), `product` (`TERM`|`LOC`|`EQUIP`).
- **Outputs:** Decline with reason, or continue.
- **Logic:** `maxTerm = EQUIP → 84, TERM → 120, LOC (else) → 36`. Decline if `termMonths < 12 || termMonths > maxTerm`.
- **Edge cases / boundaries:** 12 and the product max are inclusive (pass); 11 and max+1 decline. Any product string other than TERM/EQUIP gets the LOC max of 36 via the else branch (the combo box only offers the three products).
- **Source:** `src/LendingDesk/Forms/LoanApplicationForm.cs` L94–100.
- **Rounding:** None.

### BR-ELG-003 — Minimum credit score by product

- **Description:** Applicant credit score must meet a product-specific minimum.
- **Inputs:** `creditScore` (int), `product`.
- **Outputs:** Decline with reason, or continue.
- **Logic:** `minScore = 640`; `LOC → 660`; `EQUIP → 620`. Decline if `creditScore < minScore`.
- **Edge cases / boundaries:** Exactly 640 (TERM), 660 (LOC), 620 (EQUIP) pass; one point below declines.
- **Source:** `src/LendingDesk/Forms/LoanApplicationForm.cs` L102–110.
- **Duplication:** These thresholds are re-implemented as a pre-qualification hint in `BorrowerLookupForm.cs` — see BR-ELG-007 and Migration risks.
- **Rounding:** None.

### BR-ELG-004 — Debt-to-income cap

- **Description:** Estimated DTI (existing monthly debt service plus estimated payment on the new loan, divided by monthly income) must not exceed a product-specific cap.
- **Inputs:** `monthlyDebt` ($), `annualIncome` ($), `amount`, `termMonths`, `product`.
- **Outputs:** Decline with reason (DTI formatted `0.000`), or continue; passing DTI is persisted (rounded to 4 dp).
- **Logic:**
  - `estPayment = LoanCalculator.MonthlyPayment(amount, GetBaseRate(product), termMonths)` — note: uses the **base rate** (BR-PRC-001), not the fully priced rate (BR-PRC-005).
  - `dti = (monthlyDebt + estPayment) / (annualIncome / 12)`.
  - `maxDti = 0.40` for LOC, `0.45` otherwise. Decline if `dti > maxDti`.
- **Edge cases / boundaries:** `dti == maxDti` exactly passes (strict `>`). `annualIncome = 0` throws `DivideByZeroException`, caught by the generic handler as an "Unexpected error" message box — not a formal decline. The estimated payment inherits BR-AMT-001's rounding.
- **Source:** `src/LendingDesk/Forms/LoanApplicationForm.cs` L112–120.
- **Rounding:** `dti` itself is not rounded before comparison; it is rounded to 4 dp only for persistence (L179, `Math.Round(dti, 4)` — **banker's rounding**, the only midpoint-to-even rounding in the codebase).

### BR-ELG-005 — Loan-to-value cap

- **Description:** Collateral value is required, and LTV (amount / collateral) must not exceed a product-specific cap.
- **Inputs:** `amount`, `collateral` ($), `product`.
- **Outputs:** Decline with reason, or continue; passing LTV is persisted (rounded to 4 dp).
- **Logic:**
  - Decline if `collateral <= 0`.
  - `ltv = amount / collateral`. `maxLtv = TERM → 0.90, EQUIP → 0.85, LOC (else) → 0.80`. Decline if `ltv > maxLtv`.
- **Edge cases / boundaries:** `ltv == maxLtv` exactly passes (strict `>`). Negative collateral is caught by the `<= 0` check.
- **Source:** `src/LendingDesk/Forms/LoanApplicationForm.cs` L122–134.
- **Rounding:** `ltv` unrounded for comparison; rounded to 4 dp (banker's) for persistence at L180.

### BR-ELG-006 — Operating history (LOC only)

- **Description:** Lines of credit require at least 2 years in business.
- **Inputs:** `yearsInBusiness` (int), `product`.
- **Outputs:** Decline with reason, or approve for underwriting.
- **Logic:** Decline if `product == "LOC" && yearsInBusiness < 2`. Not checked for TERM/EQUIP.
- **Edge cases / boundaries:** Exactly 2 years passes; 1 declines.
- **Source:** `src/LendingDesk/Forms/LoanApplicationForm.cs` L136–141.
- **Rounding:** None.

### BR-ELG-007 — Pre-qualification hint (DUPLICATE)

- **Description:** On the borrower lookup screen, selecting a borrower shows a "Pre-qualified products" hint derived from credit score alone. This is a manual copy of the BR-ELG-003 thresholds (code comment: "same thresholds as the application screen — keep in sync manually! (copied 2016-03, see LEND-3987)").
- **Inputs:** `CREDIT_SCORE` (from the BORROWER grid row).
- **Outputs:** Hint string.
- **Logic:**
  - `score >= 660` → "TERM, LOC, EQUIP"
  - `score >= 640` → "TERM, EQUIP"
  - `score >= 620` → "EQUIP only"
  - else → "None — refer to special assets"
- **Edge cases / boundaries:** 660, 640, 620 are the inclusive band edges. Any conversion error blanks the label silently (bare `catch`).
- **Source:** `src/LendingDesk/Forms/BorrowerLookupForm.cs` L60–70 (in `grid_SelectionChanged`, L54–76).
- **Duplication risk:** Currently *consistent* with BR-ELG-003 (LOC 660 / TERM 640 / EQUIP 620), but it is a hint only — it ignores every other eligibility rule (amount, term, DTI, LTV, years-in-business), so a "pre-qualified" borrower can still be declined. In the migration these two implementations must collapse to one rule source. See Migration risks.
- **Rounding:** None.

## Pricing rules

All in `src/LendingDesk/Core/LoanCalculator.cs` (static class; file header warns rounding changes need Finance sign-off, ticket LEND-4471). Consumed by `PricingForm.cs` (L87–89) and, for the base rate, by BR-ELG-004.

### BR-PRC-001 — Base rate by product

- **Description:** Fixed base rate per product (last reviewed 2014-06-30 per pricing committee memo).
- **Inputs:** `productType` (`TERM`|`LOC`|`EQUIP`).
- **Outputs:** Rate in percent (decimal).
- **Logic:** `TERM → 6.50`, `LOC → 7.25`, `EQUIP → 6.90`; any other value throws `ArgumentException("Unknown product type: …")`.
- **Edge cases:** Product strings are case-sensitive exact matches; unknown product is an error, not a default.
- **Source:** `src/LendingDesk/Core/LoanCalculator.cs` L17–26 (`GetBaseRate`).
- **Parity corpus:** `parity/golden/BR-PRC-001_base_rate.json`.
- **Rounding:** None (constants).

### BR-PRC-002 — Risk spread by credit score

- **Description:** Rate spread added based on credit score band.
- **Inputs:** `creditScore` (int).
- **Outputs:** Spread in percentage points.
- **Logic (first match wins):**
  - `>= 760` → 0.00
  - `>= 720` → 0.35
  - `>= 680` → 0.85
  - `>= 640` → 1.60
  - else → 2.75
- **Edge cases / boundaries:** Band edges 760/720/680/640 are inclusive lower bounds; the parity corpus exercises 639/640/641 etc. No upper/lower score validation — 300 or 850 simply fall in the outer bands.
- **Source:** `src/LendingDesk/Core/LoanCalculator.cs` L28–35 (`GetRiskSpread`).
- **Parity corpus:** `parity/golden/BR-PRC-002_risk_spread.json`.
- **Rounding:** None.

### BR-PRC-003 — LTV adjustment

- **Description:** Rate adjustment based on loan-to-value ratio.
- **Inputs:** `ltv` (decimal ratio, 0–1 scale).
- **Outputs:** Adjustment in percentage points (can be negative).
- **Logic (first match wins):**
  - `<= 0.60` → −0.15
  - `<= 0.75` → 0.00
  - `<= 0.85` → 0.40
  - else → 0.90
- **Edge cases / boundaries:** 0.60/0.75/0.85 are inclusive upper bounds (`<=`) — note this differs in direction from the score bands. No validation of ltv range (negative or > 1 accepted).
- **Source:** `src/LendingDesk/Core/LoanCalculator.cs` L37–43 (`GetLtvAdjustment`).
- **Parity corpus:** `parity/golden/BR-PRC-003_ltv_adjustment.json`.
- **Rounding:** None.

### BR-PRC-004 — Relationship discount

- **Description:** Rate discount for deposit relationship with the bank.
- **Inputs:** `depositBalance` ($).
- **Outputs:** Discount in percentage points (subtracted in BR-PRC-005).
- **Logic:** `>= 250000` → 0.25; `>= 100000` → 0.10; else 0.00.
- **Edge cases / boundaries:** $250,000 and $100,000 are inclusive. On the pricing screen a blank deposit field is treated as 0 (`PricingForm.cs` L85).
- **Source:** `src/LendingDesk/Core/LoanCalculator.cs` L45–50 (`GetRelationshipDiscount`).
- **Parity corpus:** `parity/golden/BR-PRC-004_relationship_discount.json`.
- **Rounding:** None.

### BR-PRC-005 — Priced rate composition + floor/ceiling

- **Description:** Final priced rate is base rate + risk spread + LTV adjustment − relationship discount, clamped to a floor of 4.00% and a ceiling of 12.50%, rounded to 2 dp.
- **Inputs:** `productType`, `creditScore`, `ltv`, `depositBalance`.
- **Outputs:** Annual rate in percent, 2 dp.
- **Logic:** `rate = GetBaseRate + GetRiskSpread + GetLtvAdjustment − GetRelationshipDiscount`; then `if (rate < 4.00) rate = 4.00; if (rate > 12.50) rate = 12.50;` then round.
- **Edge cases / boundaries:** Floor/ceiling constants `RateFloor = 4.00m`, `RateCeiling = 12.50m` (L13–14). Clamping happens **before** rounding. Unknown product throws (via BR-PRC-001). With current bands the max composed rate is 7.25+2.75+0.90 = 10.90 (ceiling not reachable today) and the min is 6.50+0−0.15−0.25 = 6.10 (floor not reachable) — the clamps only matter if band values change.
- **Source:** `src/LendingDesk/Core/LoanCalculator.cs` L52–61 (`PriceRate`).
- **Parity corpus:** `parity/golden/BR-PRC-005_priced_rate.json`.
- **Rounding:** `Math.Round(rate, 2, MidpointRounding.AwayFromZero)` at L60. **Must be preserved.**

### BR-PRC-006 — Origination fee

- **Description:** Origination fee as a percentage of loan amount, with product-specific rate, minimum, and (TERM only) cap.
- **Inputs:** `amount` ($), `productType`.
- **Outputs:** Fee ($, 2 dp).
- **Logic:**
  - `TERM`: 1.00% of amount, rounded to 2 dp; minimum $500; **cap $25,000**.
  - `LOC`: 0.75% of amount, rounded to 2 dp; minimum $350; no cap.
  - `EQUIP`: 1.25% of amount, rounded to 2 dp; minimum $500; no cap.
  - Unknown product throws `ArgumentException`.
- **Edge cases / boundaries:** Rounding happens **before** min/cap clamping. TERM fee hits the $25,000 cap at amounts ≥ $2,500,000; TERM/EQUIP min binds below $50,000/$40,000; LOC min binds below ~$46,666.67.
- **Source:** `src/LendingDesk/Core/LoanCalculator.cs` L63–85 (`CalcOriginationFee`).
- **Parity corpus:** `parity/golden/BR-PRC-006_origination_fee.json`.
- **Rounding:** `Math.Round(amount * pct, 2, MidpointRounding.AwayFromZero)` at L69/L74/L78. **Must be preserved.**

## Amortization rules

### BR-AMT-001 — Monthly payment (annuity)

- **Description:** Standard annuity payment for a fully amortizing loan; straight-line division when the rate is zero.
- **Inputs:** `principal` ($), `annualRatePct` (percent), `termMonths` (int).
- **Outputs:** Monthly payment ($, 2 dp).
- **Logic:**
  - `termMonths <= 0` throws `ArgumentException`.
  - Zero rate: `Round(principal / termMonths, 2, AwayFromZero)`.
  - Otherwise: monthly rate `i = annualRatePct / 100 / 12` (exact decimal division); `pow = (decimal)Math.Pow((double)(1 + i), termMonths)` — **`(1+i)^n` is computed in double precision deliberately** ("what the original VB6 code did; kept for penny-for-penny compatibility with historical statements", L94–95); `payment = principal * i * pow / (pow − 1)`, rounded to 2 dp away-from-zero.
- **Edge cases / boundaries:** `annualRatePct == 0` exact-compare takes the straight-line branch; negative rates flow through the annuity formula. The double round-trip for `pow` is part of the behavioral contract — a pure-decimal or `double`-throughout implementation can differ by a penny.
- **Source:** `src/LendingDesk/Core/LoanCalculator.cs` L87–99 (`MonthlyPayment`).
- **Parity corpus:** `parity/golden/BR-AMT-001_monthly_payment.json`.
- **Rounding:** `Math.Round(…, 2, MidpointRounding.AwayFromZero)` at L91 and L98, **plus the double-precision `Math.Pow` intermediate**. All must be preserved.

### BR-AMT-002 — Amortization schedule

- **Description:** Builds the full per-period schedule: constant payment (BR-AMT-001), per-period interest rounded to 2 dp, principal = payment − interest, with the **final payment absorbing rounding drift** (final principal portion set to the remaining balance; actual payment = balance + interest). Terminates early if the balance reaches zero before the nominal term.
- **Inputs:** `principal`, `annualRatePct`, `termMonths`.
- **Outputs:** List of rows `{Period, Payment, Interest, Principal, Balance}`, each money field 2 dp.
- **Logic (per period 1..n):**
  - `interest = Round(balance * i, 2, AwayFromZero)`
  - `principalPortion = payment − interest`; `actualPayment = payment`
  - If last period **or** `principalPortion >= balance`: `principalPortion = balance`, `actualPayment = balance + interest`
  - `balance −= principalPortion`; emit row; `break` when `balance <= 0`.
- **Edge cases / boundaries:** Early payoff (drift makes principalPortion overtake balance before the last period) truncates the schedule; the seed data path has the same `EXIT WHEN v_balance <= 0`. Interest in the final row is computed on the pre-payoff balance, not recomputed.
- **Source:** `src/LendingDesk/Core/LoanCalculator.cs` L101–134 (`BuildSchedule`).
- **Duplication:** The identical algorithm is re-implemented in PL/SQL in `database/seed/generate_schedules.sql` (L20–43) to seed `PAYMENT_SCHEDULE` — including the zero-rate branch, per-period `ROUND(…, 2)`, drift absorption, and early exit. One material difference: PL/SQL `POWER(1+i, n)` is Oracle `NUMBER` arithmetic (~38 significant digits), **not** IEEE double like the C# `Math.Pow`, so the two implementations can disagree by a penny on some inputs. See Migration risks.
- **Parity corpus:** `parity/golden/BR-AMT-002_amortization_schedule.json`.
- **Rounding:** C#: `Math.Round(…, 2, AwayFromZero)` at L110 (interest) and L125–128 (row fields). PL/SQL: `ROUND(…, 2)` at `generate_schedules.sql` L22/L24/L29/L40. **Must be preserved.**

## Servicing rules (in-database, PL/SQL)

Both rules live in `database/plsql/pkg_lending.sql` (`PKG_LENDING` package) and are invoked from the client via stored-procedure calls in `src/LendingDesk/Data/OracleDb.cs` (`CalcLateFee` L55–68, `GetPayoffAmount` L71–84).

### BR-SVC-001 — Late fee

- **Description:** Per the 2013 servicing agreement: no fee within a 10-day grace period; otherwise 5% of the payment amount, minimum $25, capped at $150.
- **Inputs:** `p_payment_amt` (NUMBER, $), `p_days_late` (NUMBER).
- **Outputs:** Fee ($, 2 dp).
- **Logic:**
  - `p_days_late <= 10` → return 0 (day 10 is still in grace; fee starts at day 11).
  - `v_fee := ROUND(p_payment_amt * 0.05, 2)`; if `< 25` → 25; elsif `> 150` → 150.
- **Edge cases / boundaries:** Grace boundary inclusive at 10. Minimum binds for payments < $500; cap binds for payments > $3,000. Rounding happens before min/cap. Negative or zero `days_late` returns 0.
- **Source:** `database/plsql/pkg_lending.sql`, `PKG_LENDING.CALC_LATE_FEE` (body L20–39). UI entry point: `PricingForm.cs` L104–118 — note it **reuses the Loan Amount box as the payment amount** (known quirk LEND-5102).
- **Rounding:** Oracle `ROUND(x, 2)` (half away from zero) at L30. **Must be preserved** — equivalent to C# `MidpointRounding.AwayFromZero` for positive amounts.

### BR-SVC-002 — Payoff quote

- **Description:** Payoff amount = remaining principal balance + accrued simple interest since the last due date (actual/365) + all late fees ever charged on the loan.
- **Inputs:** `p_loan_id` (NUMBER), `p_as_of` (DATE). Reads `LOAN` (rate, principal, funded date), `PAYMENT_SCHEDULE` (balances/due dates), `PAYMENT` (late fees).
- **Outputs:** Payoff ($, 2 dp).
- **Logic:**
  - `v_balance = MIN(BALANCE_AFTER)`, `v_last_due = MAX(DUE_DATE)` from `PAYMENT_SCHEDULE` rows with `DUE_DATE <= p_as_of` — i.e. the balance after the most recent due payment (relies on `BALANCE_AFTER` being monotonically decreasing).
  - If no schedule rows are due yet (`v_balance IS NULL`): balance = `LOAN.PRINCIPAL`, last-due = `LOAN.FUNDED_DATE`.
  - `v_accrued = ROUND(v_balance * (v_rate/100) * (p_as_of − v_last_due) / 365, 2)`, floored at 0 (guards `p_as_of` before funding).
  - `v_late_fees = NVL(SUM(PAYMENT.LATE_FEE), 0)` — **all** late fees on the loan, with no check that they are unpaid (comment says "unpaid late fees" but the query sums every `PAYMENT.LATE_FEE`).
  - Return `ROUND(v_balance + v_accrued + v_late_fees, 2)`.
- **Edge cases / boundaries:** Day-count is actual/365 (Oracle date subtraction yields days, fractional if times differ — the client passes `DateTime.Today`, so whole days). `p_as_of` exactly on a due date includes that period's row. Missing loan raises `NO_DATA_FOUND` (surfaces as an error dialog in `StatementsForm.cs` L70–82). Assumes payments are made per schedule — actual `PAYMENT` amounts do not affect the balance used.
- **Source:** `database/plsql/pkg_lending.sql`, `PKG_LENDING.GET_PAYOFF_AMOUNT` (body L43–77).
- **Rounding:** Oracle `ROUND(x, 2)` at L66 (accrued interest) and L76 (final total). **Must be preserved.**

---

## Migration risks

1. **Duplicated pre-qualification thresholds (BR-ELG-003 vs BR-ELG-007).** The credit-score minimums (TERM 640 / LOC 660 / EQUIP 620) exist twice: as enforced eligibility checks in `LoanApplicationForm.cs` L102–110 and as a manually-copied hint in `BorrowerLookupForm.cs` L60–70 (copied 2016-03, LEND-3987, "keep in sync manually!"). They are consistent *today*, but the hint also ignores all non-score eligibility rules. The migration must consolidate to a single rule implementation and decide whether the hint should reflect full eligibility.

2. **Duplicated amortization algorithm, with a precision mismatch (BR-AMT-002).** The schedule math exists in C# (`LoanCalculator.BuildSchedule`) and in PL/SQL (`database/seed/generate_schedules.sql`). The C# version computes `(1+i)^n` via IEEE-double `Math.Pow`; the PL/SQL version uses Oracle `NUMBER` `POWER`, which has far more precision. These can produce payments that differ by $0.01 for some rate/term combinations — meaning `PAYMENT_SCHEDULE` rows in the database may not match what the client would compute. The parity corpus (`BR-AMT-001/002`) captures the **C# double-based** behavior; the migrated service must match it, and any data migration off `PAYMENT_SCHEDULE` must reconcile the two.

3. **Rounding modes are part of the contract.** All 2-dp money rounding is half-away-from-zero (`MidpointRounding.AwayFromZero` in C#, `ROUND(x,2)` in Oracle). .NET's default `Math.Round`/`decimal.Round` is banker's rounding — a naive rewrite silently changes results. Exception: the persisted DTI/LTV values use `Math.Round(x, 4)` **without** a `MidpointRounding` argument (`LoanApplicationForm.cs` L179–180), i.e. banker's rounding to 4 dp — the one place where midpoints round to even. Preserve both behaviors exactly (LEND-4471 requires Finance sign-off for changes).

4. **Double-precision `Math.Pow` in BR-AMT-001 is intentional legacy behavior.** Kept "for penny-for-penny compatibility with historical statements" (VB6 heritage). The .NET 8 service must reproduce the exact `decimal → double → Math.Pow → decimal` round-trip, not a pure-decimal power.

5. **DTI uses the base rate, not the priced rate (BR-ELG-004).** Eligibility estimates the payment at the product base rate (BR-PRC-001) before pricing runs. Reordering the new workflow to compute DTI from the final priced rate would change approve/decline outcomes.

6. **Payoff quote sums ALL late fees, not just unpaid ones (BR-SVC-002).** The code comment says "unpaid late fees" but the implementation sums every `PAYMENT.LATE_FEE` with no paid/unpaid distinction. Faithfully port the actual behavior (or get business sign-off to fix it — do not silently change it).

7. **Late-fee UI quirk (LEND-5102).** `PricingForm.cs` L108 passes the *Loan Amount* field as the payment amount to `CALC_LATE_FEE`. The rule itself (BR-SVC-001) takes a payment amount; the new UI should bind the correct field, but note this changes what users observe on this screen.

8. **No parity corpus for eligibility or servicing rules.** `parity/golden/` only covers BR-PRC-001…006 and BR-AMT-001…002. BR-ELG-001…007 and BR-SVC-001…002 (the PL/SQL rules and the duplicated thresholds — the riskiest to migrate) have no golden records. Recommend extending `tools/ParityCorpusGenerator` (and a DB-side harness for `PKG_LENDING`) before the service migration begins.

9. **Rule evaluation order and short-circuiting (eligibility).** Declines report only the *first* failing rule in the fixed order BR-ELG-001 → 002 → 003 → 004 → 005 → 006. If the new system evaluates all rules or reorders them, decline reasons (and any downstream analytics on them) will differ.

10. **Error-path semantics differ from declines.** Zero annual income (BR-ELG-004) and unknown product types throw exceptions rather than producing declines; the borrower-lookup hint swallows all errors into a blank label. Decide explicit validation behavior for these in the new system rather than inheriting accidental semantics.
