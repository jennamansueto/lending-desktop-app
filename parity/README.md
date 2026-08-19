# Parity Corpus

Golden `{ruleId, input, expected}` records captured from the **legacy** business
logic. These files are the behavioral contract for the modernization program:
the migrated .NET 8 service layer must reproduce every `expected` value
**exactly** — including legacy rounding quirks, evaluation order, and reason
strings. The corpus reflects the legacy code as it is, bugs included; never
"fix" a value by editing a JSON file by hand.

## Record format

Every file in `golden/` is a JSON array of records:

```json
{
  "ruleId": "BR-PRC-005",
  "input": { "productType": "TERM", "creditScore": 720, "ltv": 0.80, "depositBalance": 0.0 },
  "expected": 7.25
}
```

- `ruleId` — stable business-rule identifier (one rule family per file).
- `input` — the exact arguments the legacy logic was executed with.
- `expected` — the value the legacy logic actually returned for that input.
  Shape varies by rule: a scalar (rates, fees, payments), an array of
  amortization rows (BR-AMT-002), or a decision object (BR-ELG-*):

```json
"expected": {
  "decision": "DECLINED",
  "reason": "DTI 0.450 exceeds maximum 0.45.",
  "dti": null,
  "ltv": null,
  "estPaymentAtBaseRate": null
}
```

For BR-ELG records, `reason` is the decline message **verbatim** from the form
(including number formatting); `dti`, `ltv`, and `estPaymentAtBaseRate` are
populated only on approval (the values the form displays/persists).

## File → rule mapping

| File | Rule ID | Legacy source | Rule |
|---|---|---|---|
| `BR-PRC-001_base_rate.json` | BR-PRC-001 | `src/LendingDesk/Core/LoanCalculator.cs` `GetBaseRate` | Base rate per product (TERM 6.50, LOC 7.25, EQUIP 6.90) |
| `BR-PRC-002_risk_spread.json` | BR-PRC-002 | `LoanCalculator.GetRiskSpread` | Credit-score spread bands (breaks at 640/680/720/760) |
| `BR-PRC-003_ltv_adjustment.json` | BR-PRC-003 | `LoanCalculator.GetLtvAdjustment` | LTV rate adjustment (breaks at 0.60/0.75/0.85) |
| `BR-PRC-004_relationship_discount.json` | BR-PRC-004 | `LoanCalculator.GetRelationshipDiscount` | Deposit-balance discount (breaks at 100k/250k) |
| `BR-PRC-005_priced_rate.json` | BR-PRC-005 | `LoanCalculator.PriceRate` | Composite priced rate incl. 4.00 floor / 12.50 ceiling |
| `BR-PRC-006_origination_fee.json` | BR-PRC-006 | `LoanCalculator.CalcOriginationFee` | Origination fee %, per-product floors, TERM cap |
| `BR-AMT-001_monthly_payment.json` | BR-AMT-001 | `LoanCalculator.MonthlyPayment` | Annuity payment (incl. legacy double-based `Math.Pow`) |
| `BR-AMT-002_amortization_schedule.json` | BR-AMT-002 | `LoanCalculator.BuildSchedule` | Full schedules: per-period rounding, final-payment drift absorption |
| `BR-ELG-001_amount_limits.json` | BR-ELG-001 | `src/LendingDesk/Forms/LoanApplicationForm.cs` `btnSubmit_Click` (lines 82–92) | $25,000 minimum / $5,000,000 desk limit |
| `BR-ELG-002_term_limits.json` | BR-ELG-002 | `LoanApplicationForm.cs` (lines 94–100) | Term 12..max (TERM 120, LOC 36, EQUIP 84) |
| `BR-ELG-003_min_credit_score.json` | BR-ELG-003 | `LoanApplicationForm.cs` (lines 102–110) | Min credit score (TERM 640, LOC 660, EQUIP 620) |
| `BR-ELG-004_dti_cap.json` | BR-ELG-004 | `LoanApplicationForm.cs` (lines 112–120) | DTI cap (LOC 0.40, others 0.45); strictly `>` declines |
| `BR-ELG-005_ltv_cap.json` | BR-ELG-005 | `LoanApplicationForm.cs` (lines 122–134) | Collateral required; LTV cap (TERM 0.90, EQUIP 0.85, LOC 0.80) |
| `BR-ELG-006_years_in_business.json` | BR-ELG-006 | `LoanApplicationForm.cs` (lines 136–141) | LOC only: ≥ 2 years in business |
| `BR-SVC-001_late_fee.json` | BR-SVC-001 | `database/plsql/pkg_lending.sql` `PKG_LENDING.CALC_LATE_FEE` | 10-day grace; 5% of payment, min $25, cap $150 |

Notes on legacy quirks the corpus intentionally preserves:

- **Eligibility checks are ordered** (amount → term → score → DTI → LTV →
  years-in-business); only the first failing rule's reason is reported.
- BR-ELG records execute `EligibilityRules.Evaluate` in
  `tools/ParityCorpusGenerator/EligibilityRules.cs`, a **verbatim replica** of
  the form's code-behind (the WinForms handler can't run headless). If the form
  changes, the replica must be re-transcribed before regenerating.
- The DTI estimate uses the payment at the **base** rate, not the priced rate.
- DTI/LTV caps use strict `>`: a value exactly at the cap is approved.
- `MonthlyPayment` computes `(1+i)^n` through `double` (`Math.Pow`) for
  penny-for-penny compatibility with historical statements.
- `PriceRate`'s 4.00 floor / 12.50 ceiling are unreachable with current base
  rates/adjustments (max composite is 10.90, min 6.10) but are still part of
  the contract.
- BR-SVC-001 values were produced by executing the **real stored function** in
  the dockerized Oracle instance, not a re-implementation. Rounding edge:
  ROUND(payment×5%) happens before the min/cap comparison, so e.g. payment
  499.89 → 24.99 → bumped to 25.00, and 3000.10 → 150.01 → capped at 150.00.

## Regenerating

C#-sourced files (BR-PRC-*, BR-AMT-*, BR-ELG-*), from the repo root:

```bash
dotnet build Contoso.Lending.Desktop.sln
mono tools/ParityCorpusGenerator/bin/Debug/net472/ParityCorpusGenerator.exe parity/golden
```

PL/SQL-sourced files (BR-SVC-*), against the dockerized Oracle:

```bash
docker compose up -d
./database/setup-db.sh
./tools/generate-plsql-golden.sh          # writes parity/golden/BR-SVC-001_late_fee.json
```

Regeneration is deterministic (culture is pinned to invariant); a clean
checkout must produce byte-identical files. Commit regenerated files together
with the generator change that caused them.

## How the migrated service layer consumes this corpus

The corpus is designed to drive a data-driven parity test harness in the new
.NET 8 service layer:

1. Load every `parity/golden/*.json` file as test-case data (e.g. xUnit
   `[MemberData]`/`TheoryData`, one theory per rule ID).
2. For each record, map `input` onto the corresponding new-service API call —
   the JSON property names match the legacy parameter names:
   - BR-PRC-*/BR-AMT-* → pricing/amortization service methods.
   - BR-ELG-* → the eligibility/decision endpoint (full application in,
     decision out).
   - BR-SVC-001 → the late-fee calculation that replaces
     `PKG_LENDING.CALC_LATE_FEE`.
3. Assert the new output equals `expected` **exactly**:
   - decimals: exact equality (no tolerance/epsilon) — rounding behavior is
     part of the contract;
   - BR-ELG: `decision` and `reason` must match string-for-string, and
     `dti`/`ltv`/`estPaymentAtBaseRate` exactly when present;
   - BR-AMT-002: compare every row (period, payment, interest, principal,
     balance).
4. Treat any mismatch as a migration defect (or a consciously approved
   behavior change, which requires regenerating the corpus from the legacy
   code and sign-off from the business-rule owner).

The corpus deliberately encodes boundary values on both sides of every
threshold, so a passing harness demonstrates the migrated rules break at the
same points as the 2009-era originals.
