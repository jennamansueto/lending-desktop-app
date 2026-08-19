# Parity corpus

`parity/golden/*.json` is the behavioral contract of the legacy system: for every
legacy business rule, a set of `{ruleIds, input, expected}` records whose expected
values were **produced by executing the legacy code** — the WinForms code-behind,
`Core/LoanCalculator`, and the `PKG_LENDING` PL/SQL package running in Oracle.

`ruleIds` is an array of **canonical** rule IDs — the IDs of `docs/business-rules.md`,
the single ID space for the migration — listing every canonical rule that individual
case exercises. File names carry the canonical rules the file's matrix is built to pin:
ascending, contiguous runs written `first-last`, non-contiguous runs joined with `+`
(`BR-ELG-001-002_amount_limits.json`, `BR-AMT-002+004_amortization_schedule.json`).
See `docs/parity-reconciliation.md` for the rule ↔ file map in both directions.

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
xvfb-run -a mono tools/ParityCorpusGenerator/bin/Debug/net472/ParityCorpusGenerator.exe parity/golden
```

Run it from the repo root. Two runs produce byte-identical files.

Requirements beyond the pricing/amortization rules (which are pure C#):

- **A database.** `BR-SVC-*` calls the stored functions, and `BR-ELG-*` runs the
  real screens, which query and insert.
- **A display.** The eligibility rules only exist inside WinForms event handlers,
  so the generator instantiates the actual forms. `xvfb-run` is enough on Linux;
  the generator also catches and dismisses the modal validation `MessageBox` in
  order to record its text (`BR-ELG-012`).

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
  between the two copies of the rules (`BR-ELG-014` vs. the intake rules);
- two loans with **no** `PAYMENT_SCHEDULE` rows, one of them at a 0.000% rate —
  the only way to reach `GET_PAYOFF_AMOUNT`'s NULL-balance fallback, its
  negative-accrual clamp, and the zero-accrual case.

## Coverage

Canonical rule IDs per file. “Also cited by” are rules some cases in the file reach
without being its target — e.g. an approval, or a decline that a different rule got to
first; the per-record `ruleIds` is authoritative.

| File | Canonical rules pinned | Cases | Also cited by some cases |
|---|---|---|---|
| `golden/BR-PRC-001_base_rate.json` | BR-PRC-001 base rate by product | 3 | — |
| `golden/BR-PRC-002_risk_spread.json` | BR-PRC-002 risk spread by credit score | 15 | — |
| `golden/BR-PRC-003_ltv_adjustment.json` | BR-PRC-003 LTV rate adjustment | 12 | — |
| `golden/BR-PRC-004_relationship_discount.json` | BR-PRC-004 deposit relationship discount | 8 | — |
| `golden/BR-PRC-005_priced_rate.json` | BR-PRC-005 priced rate incl. clamp + rounding | 180 | — |
| `golden/BR-PRC-006_origination_fee.json` | BR-PRC-006 origination fee incl. floors/cap | 30 | — |
| `golden/BR-AMT-001_monthly_payment.json` | BR-AMT-001 monthly payment (incl. 0% rate) | 125 | — |
| `golden/BR-AMT-002+004_amortization_schedule.json` | BR-AMT-002 schedule, BR-AMT-004 final-payment drift | 5 | — |
| `golden/BR-ELG-001-002_amount_limits.json` | BR-ELG-001 amount floor, BR-ELG-002 desk ceiling | 36 | BR-ELG-011 (15) |
| `golden/BR-ELG-003_term_limits.json` | BR-ELG-003 term floor + per-product ceiling | 30 | BR-ELG-011 (15) |
| `golden/BR-ELG-004_minimum_credit_score.json` | BR-ELG-004 minimum credit score per product | 42 | BR-ELG-011 (24) |
| `golden/BR-ELG-005-006_dti_cap.json` | BR-ELG-005 DTI at base rate, BR-ELG-006 DTI cap | 30 | BR-ELG-011 (17) |
| `golden/BR-ELG-007_collateral_required.json` | BR-ELG-007 collateral value required | 15 | BR-ELG-008 (6) |
| `golden/BR-ELG-008_ltv_cap.json` | BR-ELG-008 LTV cap per product | 24 | BR-ELG-011 (12) |
| `golden/BR-ELG-009_years_in_business.json` | BR-ELG-009 years-in-business (LOC only) | 18 | BR-ELG-011 (15) |
| `golden/BR-ELG-010_rule_precedence.json` | BR-ELG-010 evaluation order / first failure wins | 8 | the rule each case stops at — BR-ELG-001, 003, 004, 006, 007, 008, 009, 011 (1 each) |
| `golden/BR-ELG-011_approval_result.json` | BR-ELG-011 approved-application result text (11 of the 12) | 12 | BR-ELG-006 (1 case built to approve declines on the LOC DTI cap) |
| `golden/BR-ELG-012_numeric_validation.json` | BR-ELG-012 numeric validation dialog | 10 | — |
| `golden/BR-ELG-014_prequal_hint.json` | BR-ELG-014 pre-qualification hint | 11 | — |
| `golden/BR-ELG-014_prequal_hint_divergence.json` | BR-ELG-014 vs. the intake screen | 9 | BR-ELG-001/003/004/006/008/009/011 |
| `golden/BR-SVC-001-002_late_fee.json` | BR-SVC-001 grace period (all 150), BR-SVC-002 fee + floor/cap (the 75 past grace) | 150 | — |
| `golden/BR-SVC-003-007_payoff_quote_scheduled.json` | BR-SVC-003 total, 004 aggregates, 006 accrual, 007 fees | 55 | BR-SVC-005 (20) |
| `golden/BR-SVC-003-007_payoff_quote_no_schedule.json` | BR-SVC-003, 004, 005 fallback, 006, 007 | 12 | — |
| **Total** | **29 of the 49 canonical rules** | **840** | 23 files |

The 20 canonical rules with no golden records (`BR-ELG-013`, `BR-ELG-015`,
`BR-PRC-007`, `BR-PRC-008`, `BR-AMT-003`, `BR-AMT-005`, `BR-SVC-008`…`011`, all ten
`BR-DAT-*`) are each explained in `docs/parity-reconciliation.md`, with the parity level
that does verify them.

## Rule notes

Where the legacy behavior is surprising, the corpus is the specification:

- **BR-ELG-001..009** — the intake screen evaluates amount → term → credit score
  → DTI → collateral presence → LTV → years-in-business and stops at the first
  failure, so a broken application only ever reports one reason (`BR-ELG-010`).
  Every message string is recorded verbatim, including the limits interpolated
  into it (`"Term must be between 12 and 84 months for product EQUIP."`).
- **BR-ELG-006 / BR-ELG-008** — the caps are compared against the *unrounded*
  ratio but printed rounded to three decimals, so
  `LTV 0.900 exceeds maximum 0.90` is a genuine legacy decline for an LTV of
  0.9000001, while an LTV of exactly 0.90 is approved and prints the same 0.900.
- **BR-ELG-012** — an unparseable field aborts the evaluation with a modal
  dialog and no decision at all. The borrower id is parsed only while *saving*,
  so an application that passes every rule but has a bad borrower id also ends
  in that dialog — after the rules have already run.
- **BR-ELG-014** — the lookup screen owns a hand-copied duplicate of
  the credit-score rules (`"keep in sync manually! (copied 2016-03, see
  LEND-3987)"`). The score thresholds still match, but the hint is score-only: it
  pre-qualifies a borrower for LOC with 0 or 1 years in business, and ignores
  amount, term, DTI and LTV, all of which the intake screen declines on.
  `BR-ELG-014_prequal_hint_divergence.json` records **both** screens' answers for the same borrower plus a
  `ScreensAgree` flag; the disagreeing cases are the contract, not a defect to
  reconcile.
- **BR-SVC-001 / BR-SVC-002** — the grace period is `days_late <= 10`, so day 10 is free and
  day 11 is not (day 10.5 is also charged). The $25 floor applies to $0 and even
  negative payment amounts, and the $150 cap is reached at exactly $3,000.
- **BR-SVC-003…007** — the balance is `MIN(BALANCE_AFTER)` over due dates already
  reached, interest accrues actual/365 from the last such due date, and **all**
  late fees ever recorded on the loan are added regardless of the as-of date.
  Before the first due date the quote falls back to the original principal
  accruing from the funded date, and an as-of date before funding has its
  negative accrual clamped to zero.
