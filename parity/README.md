# Parity corpus

`parity/golden/*.json` is the behavioral contract of the legacy system: for every
legacy business rule, a set of `{ruleId, input, expected}` records whose expected
values were **produced by executing the legacy code** — the WinForms code-behind,
`Core/LoanCalculator`, and the `PKG_LENDING` PL/SQL package running in Oracle.

Nothing in here is hand-derived. Legacy quirks are recorded as-is: strict `>`
comparisons that let a value sitting exactly on a cap through while the message
prints the rounded figure, the $25 late-fee floor applying to a $0 payment, the
pre-qualification hint contradicting the intake screen, and so on. **Do not
"correct" a golden value** — if the migrated service disagrees with one, the
migrated service is what changed.

## Regenerating

```bash
docker compose up -d && ./database/setup-db.sh     # Oracle + LENDING schema
dotnet build Contoso.Lending.Desktop.sln
mono tools/ParityCorpusGenerator/bin/Debug/net472/ParityCorpusGenerator.exe parity/golden
```

Run it from the repo root. Two runs produce byte-identical files.

Requirements beyond the pricing/amortization rules (which are pure C#):

- **A database.** `BR-SVC-*` calls the stored functions, and `BR-ELG-*` runs the
  real screens, which query and insert.
- **A display.** The eligibility rules only exist inside WinForms event handlers,
  so the generator instantiates the actual forms. `xvfb-run` is enough on Linux;
  the generator also catches and dismisses the modal validation `MessageBox` in
  order to record its text (`BR-ELG-010`).

### What keeps it deterministic

- No `now()` anywhere: payoff as-of dates are derived from the pinned
  `FUNDED_DATE`/`DUE_DATE` values of the seeded and fixture loans, and each
  record carries the loan state it depends on under `input.loanState`.
- Culture is pinned to `en-US`, because the approved-application text formats the
  estimated payment with the current culture.
- `parity/fixtures/parity_fixtures.sql` is applied at the start of every run. It
  is idempotent and only ever touches IDs `>= 9000`; the demo seed data in
  `database/seed/` is never modified.
- The intake screen persists every application it approves, so the generator
  deletes those rows (`APP_ID >= 1000`, i.e. sequence-generated only) at the end
  of the run, leaving the database in the state the next run expects.

### Why the fixtures exist

The demo seed data cannot reach some legacy paths, so
`parity/fixtures/parity_fixtures.sql` adds:

- borrowers sitting exactly on every pre-qualification score threshold
  (619/620/621, 639/640/641, 659/660/661, plus 300 and 850), so the lookup
  screen's hint can be *executed* at each boundary instead of reasoned about;
- borrowers whose score/years-in-business combination exposes the divergence
  between the two copies of the rules (`BR-ELG-012`);
- two loans with **no** `PAYMENT_SCHEDULE` rows, one of them at a 0.000% rate —
  the only way to reach `GET_PAYOFF_AMOUNT`'s NULL-balance fallback, its
  negative-accrual clamp, and the zero-accrual case.

## Coverage

| Rule | File | Cases |
|---|---|---|
| BR-PRC-001 base rate by product | `golden/BR-PRC-001_base_rate.json` | 3 |
| BR-PRC-002 risk spread by credit score | `golden/BR-PRC-002_risk_spread.json` | 15 |
| BR-PRC-003 LTV rate adjustment | `golden/BR-PRC-003_ltv_adjustment.json` | 12 |
| BR-PRC-004 deposit relationship discount | `golden/BR-PRC-004_relationship_discount.json` | 8 |
| BR-PRC-005 priced rate incl. floor/ceiling clamping | `golden/BR-PRC-005_priced_rate.json` | 180 |
| BR-PRC-006 origination fee incl. min/max clamps | `golden/BR-PRC-006_origination_fee.json` | 30 |
| BR-AMT-001 monthly payment (incl. 0% rate) | `golden/BR-AMT-001_monthly_payment.json` | 125 |
| BR-AMT-002 amortization schedule, final-payment drift | `golden/BR-AMT-002_amortization_schedule.json` | 5 |
| BR-ELG-001 loan amount floor/ceiling | `golden/BR-ELG-001_amount_limits.json` | 36 |
| BR-ELG-002 term floor + per-product ceiling | `golden/BR-ELG-002_term_limits.json` | 30 |
| BR-ELG-003 minimum credit score per product | `golden/BR-ELG-003_minimum_credit_score.json` | 42 |
| BR-ELG-004 DTI cap per product | `golden/BR-ELG-004_dti_cap.json` | 30 |
| BR-ELG-005 collateral value required | `golden/BR-ELG-005_collateral_required.json` | 15 |
| BR-ELG-006 LTV cap per product | `golden/BR-ELG-006_ltv_cap.json` | 24 |
| BR-ELG-007 years-in-business (LOC only) | `golden/BR-ELG-007_years_in_business.json` | 18 |
| BR-ELG-008 approved-application result text | `golden/BR-ELG-008_approval_result.json` | 12 |
| BR-ELG-009 rule evaluation order / first failure wins | `golden/BR-ELG-009_rule_precedence.json` | 8 |
| BR-ELG-010 numeric validation dialog | `golden/BR-ELG-010_numeric_validation.json` | 10 |
| BR-ELG-011 pre-qualification hint (BorrowerLookupForm) | `golden/BR-ELG-011_prequal_hint.json` | 11 |
| BR-ELG-012 hint vs. intake screen divergence | `golden/BR-ELG-012_prequal_hint_divergence.json` | 9 |
| BR-SVC-001 late fee: grace, 5%, $25 floor, $150 cap | `golden/BR-SVC-001_late_fee.json` | 150 |
| BR-SVC-002 payoff quote (scheduled loans) | `golden/BR-SVC-002_payoff_quote.json` | 55 |
| BR-SVC-003 payoff quote (no schedule / 0% / clamp) | `golden/BR-SVC-003_payoff_quote_no_schedule.json` | 12 |
| **Total** | **23 files** | **840** |

## Rule notes

Where the legacy behavior is surprising, the corpus is the specification:

- **BR-ELG-001..009** — the intake screen evaluates amount → term → credit score
  → DTI → collateral presence → LTV → years-in-business and stops at the first
  failure, so a broken application only ever reports one reason (`BR-ELG-009`).
  Every message string is recorded verbatim, including the limits interpolated
  into it (`"Term must be between 12 and 84 months for product EQUIP."`).
- **BR-ELG-004 / BR-ELG-006** — the caps are compared against the *unrounded*
  ratio but printed rounded to three decimals, so
  `LTV 0.900 exceeds maximum 0.90` is a genuine legacy decline for an LTV of
  0.9000001, while an LTV of exactly 0.90 is approved and prints the same 0.900.
- **BR-ELG-010** — an unparseable field aborts the evaluation with a modal
  dialog and no decision at all. The borrower id is parsed only while *saving*,
  so an application that passes every rule but has a bad borrower id also ends
  in that dialog — after the rules have already run.
- **BR-ELG-011 / BR-ELG-012** — the lookup screen owns a hand-copied duplicate of
  the credit-score rules (`"keep in sync manually! (copied 2016-03, see
  LEND-3987)"`). The score thresholds still match, but the hint is score-only: it
  pre-qualifies a borrower for LOC with 0 or 1 years in business, and ignores
  amount, term, DTI and LTV, all of which the intake screen declines on.
  `BR-ELG-012` records **both** screens' answers for the same borrower plus a
  `ScreensAgree` flag; the disagreeing cases are the contract, not a defect to
  reconcile.
- **BR-SVC-001** — the grace period is `days_late <= 10`, so day 10 is free and
  day 11 is not (day 10.5 is also charged). The $25 floor applies to $0 and even
  negative payment amounts, and the $150 cap is reached at exactly $3,000.
- **BR-SVC-002/003** — the balance is `MIN(BALANCE_AFTER)` over due dates already
  reached, interest accrues actual/365 from the last such due date, and **all**
  late fees ever recorded on the loan are added regardless of the as-of date.
  Before the first due date the quote falls back to the original principal
  accruing from the funded date, and an as-of date before funding has its
  negative accrual clamped to zero.
