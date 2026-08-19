# Rule ID reconciliation — catalog ↔ parity corpus (Phase 1E gate)

`docs/business-rules.md` and `parity/golden/` were authored in parallel and assigned
**different meanings to the same IDs** (catalog `BR-ELG-002` = maximum desk limit vs.
corpus `BR-ELG-002_term_limits.json`; catalog `BR-SVC-002` = late fee amount vs. corpus
`BR-SVC-002` = payoff quote). This document closes that gap: the catalog IDs are
**canonical**, the corpus has been retagged onto them, and every one of the 49 canonical
rules is accounted for below with the evidence that verifies it.

**No expected value changed.** Only rule IDs, file names and the record's ID field
(`ruleId` string → `ruleIds` array) changed — see [§5](#5-verification).

## 1. Conventions

* **Canonical ID** = the ID in `docs/business-rules.md`. Nothing else assigns IDs.
* Every golden record carries `ruleIds`: an **array** of the canonical rules that
  individual case exercises — the rule(s) its matrix targets plus, for intake cases, the
  rule the screen actually landed on (an approval is `BR-ELG-011`; a decline is the rule
  that produced the message). The array is the authoritative statement of coverage; the
  tables here are derived from it.
* **File names** carry the canonical rules a file's matrix is built to pin: ascending,
  contiguous runs written `first-last`, non-contiguous runs joined with `+`. Files
  pinning a single rule keep the bare ID.
  Examples: `BR-ELG-001-002_amount_limits.json` (floor + ceiling),
  `BR-AMT-002+004_amortization_schedule.json` (schedule + final-period absorption),
  `BR-SVC-003-007_payoff_quote_scheduled.json`.
* Case counts below are **records citing that rule**, counted from `ruleIds`.

### Parity levels

| Level | What it is | Artifacts in this repo |
|---|---|---|
| **L1** UI | Golden screenshots + a machine-readable screen/control inventory | `docs/golden/*.png`, `docs/golden/screen-inventory.json` |
| **L2** Rules | The golden corpus: legacy-executed `{ruleIds, input, expected}` records | `parity/golden/*.json` (23 files, 840 cases) |
| **L3** Data | Deterministic, order-independent data checksums + data-dictionary dump | `database/checks/checks-oracle.sql`, `checks-postgres.sql`, `profile-dictionary.sql`, `baseline-oracle.txt` |
| **L4** End-to-end | Driving the running app (or its successor) through a screen flow and comparing the outcome | to be built in Phase 2; the flows are enumerated in `docs/golden/screen-inventory.json` |

"L2" is what "corpus-covered" means in the tables below.

## 2. What was retagged

The corpus files whose IDs collided with the catalog. Pricing and amortization IDs
already agreed and were not renumbered.

| Old corpus file / `ruleId` | Canonical `ruleIds` | New file |
|---|---|---|
| `BR-AMT-002_amortization_schedule.json` | BR-AMT-002, BR-AMT-004 | `BR-AMT-002+004_amortization_schedule.json` |
| `BR-ELG-001_amount_limits.json` | BR-ELG-001, BR-ELG-002 (+ decider) | `BR-ELG-001-002_amount_limits.json` |
| `BR-ELG-002_term_limits.json` | BR-ELG-003 (+ decider) | `BR-ELG-003_term_limits.json` |
| `BR-ELG-003_minimum_credit_score.json` | BR-ELG-004 (+ decider) | `BR-ELG-004_minimum_credit_score.json` |
| `BR-ELG-004_dti_cap.json` | BR-ELG-005, BR-ELG-006 (+ decider) | `BR-ELG-005-006_dti_cap.json` |
| `BR-ELG-005_collateral_required.json` | BR-ELG-007 (+ decider) | `BR-ELG-007_collateral_required.json` |
| `BR-ELG-006_ltv_cap.json` | BR-ELG-008 (+ decider) | `BR-ELG-008_ltv_cap.json` |
| `BR-ELG-007_years_in_business.json` | BR-ELG-009 (+ decider) | `BR-ELG-009_years_in_business.json` |
| `BR-ELG-008_approval_result.json` | BR-ELG-011 (the decider per case) | `BR-ELG-011_approval_result.json` |
| `BR-ELG-009_rule_precedence.json` | BR-ELG-010 (+ decider) | `BR-ELG-010_rule_precedence.json` |
| `BR-ELG-010_numeric_validation.json` | BR-ELG-012 | `BR-ELG-012_numeric_validation.json` |
| `BR-ELG-011_prequal_hint.json` | BR-ELG-014 | `BR-ELG-014_prequal_hint.json` |
| `BR-ELG-012_prequal_hint_divergence.json` | BR-ELG-014 + the intake rule that declines the same borrower | `BR-ELG-014_prequal_hint_divergence.json` |
| `BR-SVC-001_late_fee.json` | BR-SVC-001 (all), BR-SVC-002 (past grace) | `BR-SVC-001-002_late_fee.json` |
| `BR-SVC-002_payoff_quote.json` | BR-SVC-003, 004, 006, 007 (+ 005 pre-first-payment) | `BR-SVC-003-007_payoff_quote_scheduled.json` |
| `BR-SVC-003_payoff_quote_no_schedule.json` | BR-SVC-003, 004, 005, 006, 007 | `BR-SVC-003-007_payoff_quote_no_schedule.json` |

Generator changes: `tools/ParityCorpusGenerator/CanonicalRules.cs` (new — the canonical
ID helper and the observed-result → canonical-rule mapping), `Program.cs` (file names),
`EligibilityCorpus.cs` and `ServicingCorpus.cs` (`ruleIds` per record). No harness and no
legacy source was touched.

## 3. Forward map — every canonical rule

All 49 canonical IDs. Corpus-covered rules name the file(s) and the number of records
citing them; the rest name **why** no golden record can or should exist and the level
that verifies them instead.

### Eligibility (BR-ELG)

| Rule | Name | Coverage |
|---|---|---|
| BR-ELG-001 | Minimum loan amount $25,000 | **L2** `BR-ELG-001-002_amount_limits.json` (36) + `BR-ELG-010_rule_precedence.json` (1) + `BR-ELG-014_prequal_hint_divergence.json` (1) = 38 |
| BR-ELG-002 | Maximum desk limit $5,000,000 | **L2** `BR-ELG-001-002_amount_limits.json` (36) |
| BR-ELG-003 | Term limits by product | **L2** `BR-ELG-003_term_limits.json` (30) + precedence (1) + divergence (1) = 32 |
| BR-ELG-004 | Minimum credit score by product | **L2** `BR-ELG-004_minimum_credit_score.json` (42) + precedence (1) + divergence (2) = 45 |
| BR-ELG-005 | DTI computed at the **base** rate | **L2** `BR-ELG-005-006_dti_cap.json` (30) |
| BR-ELG-006 | DTI cap by product | **L2** `BR-ELG-005-006_dti_cap.json` (30) + `BR-ELG-011_approval_result.json` (1) + precedence (1) + divergence (1) = 33 |
| BR-ELG-007 | Collateral value required | **L2** `BR-ELG-007_collateral_required.json` (15) + precedence (1) = 16 |
| BR-ELG-008 | LTV computation and cap | **L2** `BR-ELG-008_ltv_cap.json` (24) + `BR-ELG-007_collateral_required.json` (6, tiny-but-positive collateral) + precedence (1) + divergence (1) = 32 |
| BR-ELG-009 | LOC requires ≥ 2 years in business | **L2** `BR-ELG-009_years_in_business.json` (18) + precedence (1) + divergence (2) = 21 |
| BR-ELG-010 | Evaluation order / first-failure short circuit | **L2** `BR-ELG-010_rule_precedence.json` (8) — each case breaks several rules and the expected value is the single message that wins |
| BR-ELG-011 | Approval outcome + persistence as `SUBMITTED` | **L2** `BR-ELG-011_approval_result.json` (11) + 100 approving cases across the other intake files = 111. *Note:* the corpus pins the approval **result text** (DTI/LTV to 3 decimals, currency-formatted payment); the `LOAN_APPLICATION` insert itself is L3 — the generator deletes the rows it creates (`APP_ID >= 1000`) to stay deterministic |
| BR-ELG-012 | Numeric input parsing and failure handling | **L2** `BR-ELG-012_numeric_validation.json` (10) — the modal dialog title/text is the expected value |
| BR-ELG-013 | Product domain restricted to TERM/LOC/EQUIP | **not corpus-coverable — L1.** The domain is enforced by the `ComboBox` being `DropDownList` with three items and `SelectedIndex = 0`; there is no input by which the legacy code could be *asked* for an out-of-domain product, so there is no `{input, expected}` pair to record. Evidence: `docs/golden/03_loan_application_form.png`, `02_pricing_form.png` and the `options: ["TERM","LOC","EQUIP"]` entries in `docs/golden/screen-inventory.json`. The database half of the same rule is BR-DAT-002 (L3) |
| BR-ELG-014 | Pre-qualification hint (duplicate of BR-ELG-004) | **L2** `BR-ELG-014_prequal_hint.json` (11, one fixture borrower per threshold) + `BR-ELG-014_prequal_hint_divergence.json` (9) = 20. The divergence records both screens' answers and a `ScreensAgree` flag; **the disagreements are the preserved contract**, not a defect to reconcile |
| BR-ELG-015 | Borrower search predicate | **not corpus-coverable — L3 + L4.** It is a query, not a decision: the expected value is a *result set* over borrower data (`LIKE '%…%'` on upper-cased legal name or tax id, unescaped user wildcards, `ACTIVE_LOANS` counting every `LOAN` row regardless of status). Its correctness is data-dependent, so it is pinned by the `BORROWER`/`LOAN` checksums in `database/checks/baseline-oracle.txt` (L3) plus an L4 search-flow comparison; recording a result set in the corpus would duplicate the seed data, not the rule |

### Pricing (BR-PRC)

| Rule | Name | Coverage |
|---|---|---|
| BR-PRC-001 | Base rate by product | **L2** `BR-PRC-001_base_rate.json` (3) |
| BR-PRC-002 | Risk spread by credit score | **L2** `BR-PRC-002_risk_spread.json` (15) |
| BR-PRC-003 | LTV adjustment | **L2** `BR-PRC-003_ltv_adjustment.json` (12) |
| BR-PRC-004 | Relationship (deposit) discount | **L2** `BR-PRC-004_relationship_discount.json` (8) |
| BR-PRC-005 | Priced rate build-up, clamp, rounding | **L2** `BR-PRC-005_priced_rate.json` (180). Known residual gap (also stated in the catalog): the matrix's observed range is 6.10-10.90, so the `4.00` floor and `12.50` ceiling are **not** exercised and must be ported from the code |
| BR-PRC-006 | Origination fee with floors/cap | **L2** `BR-PRC-006_origination_fee.json` (30) — TERM capped at $25,000, LOC/EQUIP uncapped, per-product floors |
| BR-PRC-007 | Unknown product type rejection | **not corpus-coverable — L1 + L4.** The rule is `throw new ArgumentException("Unknown product type: " + productType)`. Its expected value is an exception, not a value, and the input that reaches it cannot be produced from either screen (BR-ELG-013 limits the combo box to three items), so the corpus generator would have to call the calculator with an input no user can supply. Verified as an unreachable path by the L1 control inventory, and by an L4 negative test once the service layer accepts a product string over the wire — where it becomes **reachable** and must be preserved |
| BR-PRC-008 | Pricing screen orchestration + blank-deposit default | **not corpus-coverable — L1 + L4.** It is screen wiring, not a rule: which boxes are parsed, that a blank deposit box defaults to `0m` (the only optional numeric input), the label format strings, and that the pricing screen deliberately enforces **no** eligibility rule. The individual computations it calls are L2 (BR-PRC-005/006, BR-AMT-001/002). Evidence: `docs/golden/02_pricing_form.png` + `screen-inventory.json` (L1) and an L4 price-a-loan flow |

### Amortization (BR-AMT)

| Rule | Name | Coverage |
|---|---|---|
| BR-AMT-001 | Monthly payment (annuity; 0% special case) | **L2** `BR-AMT-001_monthly_payment.json` (125). Pins the legacy `double` round-trip inside the annuity factor |
| BR-AMT-002 | Amortization schedule construction | **L2** `BR-AMT-002+004_amortization_schedule.json` (5 full schedules, every period recorded) |
| BR-AMT-003 | Non-positive term rejection | **not corpus-coverable — L4.** `if (termMonths <= 0) throw new ArgumentException("termMonths must be positive")`: the observable is a thrown exception with a verbatim message, and the corpus record shape has no place for one (recording it would mean inventing an `expected` value that the legacy code never returned). The message is captured verbatim in the catalog; L4 asserts it end-to-end. Note the intake screen rejects such terms earlier (BR-ELG-003, L2-covered), so this path is only reachable from the pricing screen |
| BR-AMT-004 | Final-period drift absorption / early termination | **L2** `BR-AMT-002+004_amortization_schedule.json` (5) — every schedule runs to its final period, so all 5 records pin the `>=` absorption; e.g. 450000/7.25/84 ⇒ periods 1-83 `6846.83`, period 84 `6847.19` |
| BR-AMT-005 | Second (PL/SQL) implementation of BR-AMT-001/002 | **not corpus-coverable — L3.** The generator's corpus records C# return values; this rule is the *other* implementation, whose output is the `PAYMENT_SCHEDULE` rows written by `database/seed/generate_schedules.sql` at setup. Its fingerprint is the `PAYMENT_SCHEDULE` `ROW_COUNT`/`SUM`/`SUM_ROUND`/`ROW_HASH`/`DATE_MIN`/`DATE_MAX` checks in `database/checks/baseline-oracle.txt` (L3), which also pins the `ADD_MONTHS(funded, p)` due-date assignment that has no C# counterpart. The documented divergence risk (Oracle `POWER` in `NUMBER` vs. C# `double`) stays open by design: the migration must pick one implementation as authoritative |

### Servicing (BR-SVC)

| Rule | Name | Coverage |
|---|---|---|
| BR-SVC-001 | Late fee grace period (`<= 10` ⇒ 0) | **L2** `BR-SVC-001-002_late_fee.json` (150 — every case passes through the grace test, incl. day 10, 10.5, 11 and negatives) |
| BR-SVC-002 | Late fee 5%, floor $25, cap $150 | **L2** `BR-SVC-001-002_late_fee.json` (75 — the cases past grace, where the fee arithmetic runs; incl. the $25 floor on $0 and negative payments and the cap reached at exactly $3,000) |
| BR-SVC-003 | Payoff = balance + accrued interest + late fees | **L2** `BR-SVC-003-007_payoff_quote_scheduled.json` (55) + `…_no_schedule.json` (12) = 67 |
| BR-SVC-004 | Payoff balance / last-due-date derivation | **L2** same two files (67). Preserves the legacy `MIN(BALANCE_AFTER)` / `MAX(DUE_DATE)` **independent aggregates** — recorded as-is, not fixed |
| BR-SVC-005 | Pre-first-payment fallback | **L2** `…_no_schedule.json` (12, all cases) + `…_scheduled.json` (20, as-of dates before the first due date) = 32 |
| BR-SVC-006 | Accrued interest actual/365, floored at 0 | **L2** same two files (67), incl. a 0% loan (zero accrual) and an as-of date before funding (negative accrual clamped) |
| BR-SVC-007 | Late-fee component of payoff (all recorded fees) | **L2** same two files (67). Preserves the legacy behaviour that **every** historical late fee is added regardless of the as-of date |
| BR-SVC-008 | Late fee screen: payment amount source | **not corpus-coverable — L1 + L4.** The rule is UI plumbing (`LEND-5102`): the screen passes the **Loan Amount** box as the *payment* amount, so any `days > 10` displays the $150 cap. The computation itself is BR-SVC-002 (L2-covered); what needs pinning is which control feeds it, which lives in `docs/golden/02_pricing_form.png` + `screen-inventory.json` (L1) and in an L4 click-through |
| BR-SVC-009 | Payoff quote screen: as-of date = today | **not corpus-coverable — L1 + L4.** The as-of date is `DateTime.Today` on the workstation, and the label mixes `ToShortDateString()` with `C2` currency, both culture-dependent. A golden record of it would be non-deterministic — exactly what the corpus forbids (`parity/README.md` "no `now()` anywhere"): the payoff cases instead use as-of dates derived from pinned funded/due dates. The "as-of = today, not user-selectable, no back-dating UI" behaviour is L1 (`05_statements_form.png`) + L4 |
| BR-SVC-010 | Statement schedule retrieval | **not corpus-coverable — L3 + L1.** A pass-through `SELECT … FROM PAYMENT_SCHEDULE ORDER BY PERIOD_NO` that displays the **stored** schedule and never recomputes it; the expected value is the table's contents, fingerprinted by the `PAYMENT_SCHEDULE` checks in `database/checks/baseline-oracle.txt` (L3), with the grid rendering at L1. Its unguarded `int.Parse` (blank loan id ⇒ unhandled `FormatException`) is an exception path, like BR-AMT-003 |
| BR-SVC-011 | Statement CSV export format and destination | **not corpus-coverable — L1 + L4.** The observable is a **file on disk** (hard-coded header, comma-joined grid cells, `\r\n`, UTF-8 without BOM, written to `Path.GetTempPath()`, never the configured `StatementExportPath`) whose cell formatting follows the workstation culture. The corpus records in-process return values, so the artifact to compare is the exported file itself: an L4 export-and-diff, with the confirmation dialog at L1 |

### Data (BR-DAT)

All ten data rules are schema-level: their observable is the shape and content of the
LENDING schema, not a value the application returns for an input. They are verified by
**L3** — `database/checks/profile-dictionary.sql` (structure, straight from the Oracle
data dictionary: `## TABLES`, `## COLUMNS`, `## COLUMN_DEFAULTS`, `## CONSTRAINTS`,
`## CONSTRAINT_COLUMNS`, `## INDEXES`, `## SEQUENCES`) and
`database/checks/checks-oracle.sql` / `checks-postgres.sql`, whose Oracle output is
pinned in `database/checks/baseline-oracle.txt` (126 deterministic
`CHECK|<TABLE>|<KIND>|<COLUMN>|<VALUE>` lines) and which is the artifact the migrated
Postgres schema must reproduce line-for-line.

| Rule | Name | Coverage |
|---|---|---|
| BR-DAT-001 | `BORROWER` structure, defaults, uniqueness | **L3** — `## TABLES`/`## COLUMNS`/`## CONSTRAINTS` (PK, `TAX_ID` unique, `SYSDATE` default) + `BORROWER` `ROW_COUNT`/`TEXT_HASH`/`DATE_HASH`/`NULL_COUNT`/`ROW_HASH` |
| BR-DAT-002 | `LOAN_APPLICATION.PRODUCT_TYPE` domain CHECK | **L3** — the `CHECK` clause text in `## CONSTRAINTS` (its UI counterpart is BR-ELG-013, L1). Not corpus-coverable: the intake screen cannot submit an out-of-domain product, so the constraint is never observed to reject anything through the app |
| BR-DAT-003 | `LOAN_APPLICATION` defaults, nullability, DTI/LTV precision | **L3** — `## COLUMN_DEFAULTS` (`STATUS='SUBMITTED'`, `SYSDATE`) and the `NUMBER(p,s)` precision in `## COLUMNS`, plus the `LOAN_APPLICATION` sums/hashes. The rounding *behaviour* the columns store is L2 (BR-ELG-005/008) |
| BR-DAT-004 | `LOAN` structure and defaults (no product CHECK) | **L3** — `## CONSTRAINTS` proves the **absence** of a `PRODUCT_TYPE` check and of `NOT NULL` on `APP_ID`; a golden record cannot express an absent constraint |
| BR-DAT-005 | `PAYMENT_SCHEDULE` composite key | **L3** — `## CONSTRAINT_COLUMNS` (`PK_PAYMENT_SCHEDULE (LOAN_ID, PERIOD_NO)`) + the `PAYMENT_SCHEDULE` row/date/hash checks |
| BR-DAT-006 | `PAYMENT` structure and zero defaults | **L3** — `## COLUMN_DEFAULTS` (`DAYS_LATE`/`LATE_FEE` default 0) + `PAYMENT` sums/hashes. The fee *rule* that fills those columns is L2 (BR-SVC-001/002) |
| BR-DAT-007 | Referential integrity, all `NO ACTION` | **L3** — the five FKs and their (absent) delete rules in `## CONSTRAINTS`; the missing `PAYMENT → PAYMENT_SCHEDULE` FK is likewise visible only as an absence |
| BR-DAT-008 | Sequences and their start values | **L3** — `## SEQUENCES` plus the `SEQ_LAST_NUMBER` checks for `SEQ_LOAN_APPLICATION`, `SEQ_LOAN`, `SEQ_PAYMENT` in `baseline-oracle.txt`. Sequence values are deliberately kept out of the corpus: the generator deletes the applications it inserts so runs stay byte-identical, which means sequence advance is *not* a golden observable |
| BR-DAT-009 | Access-path indexes | **L3** — `## INDEXES`/`## INDEX_COLUMNS`. Performance/access-path only: no index here changes a result, so there is no behavior for a golden record to pin |
| BR-DAT-010 | Configuration values and environment labelling | **not data or rules — L1.** `App.config` values (connection string with an embedded password, `Environment=PROD`, the never-read `StatementExportPath`) and the `"Connected: PROD"` banner composed in `MainForm`. The observable is a config file plus a label: `docs/golden/01_main_form.png` (L1). Migration turns these into config/secrets, so nothing here becomes L2 |

## 4. Reverse map — every corpus file → canonical rules

| File | Cases | Canonical rules cited by its records |
|---|---|---|
| `BR-PRC-001_base_rate.json` | 3 | BR-PRC-001 |
| `BR-PRC-002_risk_spread.json` | 15 | BR-PRC-002 |
| `BR-PRC-003_ltv_adjustment.json` | 12 | BR-PRC-003 |
| `BR-PRC-004_relationship_discount.json` | 8 | BR-PRC-004 |
| `BR-PRC-005_priced_rate.json` | 180 | BR-PRC-005 |
| `BR-PRC-006_origination_fee.json` | 30 | BR-PRC-006 |
| `BR-AMT-001_monthly_payment.json` | 125 | BR-AMT-001 |
| `BR-AMT-002+004_amortization_schedule.json` | 5 | BR-AMT-002 (5), BR-AMT-004 (5) |
| `BR-ELG-001-002_amount_limits.json` | 36 | BR-ELG-001 (36), BR-ELG-002 (36), BR-ELG-011 (15 approvals) |
| `BR-ELG-003_term_limits.json` | 30 | BR-ELG-003 (30), BR-ELG-011 (15) |
| `BR-ELG-004_minimum_credit_score.json` | 42 | BR-ELG-004 (42), BR-ELG-011 (24) |
| `BR-ELG-005-006_dti_cap.json` | 30 | BR-ELG-005 (30), BR-ELG-006 (30), BR-ELG-011 (17) |
| `BR-ELG-007_collateral_required.json` | 15 | BR-ELG-007 (15), BR-ELG-008 (6 — collateral positive but tiny, so LTV declines first) |
| `BR-ELG-008_ltv_cap.json` | 24 | BR-ELG-008 (24), BR-ELG-011 (12) |
| `BR-ELG-009_years_in_business.json` | 18 | BR-ELG-009 (18), BR-ELG-011 (15) |
| `BR-ELG-010_rule_precedence.json` | 8 | BR-ELG-010 (8) + the winning rule per case: BR-ELG-001, 003, 004, 006, 007, 008, 009, 011 (1 each) |
| `BR-ELG-011_approval_result.json` | 12 | BR-ELG-011 (11), BR-ELG-006 (1 — a case built to approve declines on the LOC DTI cap) |
| `BR-ELG-012_numeric_validation.json` | 10 | BR-ELG-012 |
| `BR-ELG-014_prequal_hint.json` | 11 | BR-ELG-014 |
| `BR-ELG-014_prequal_hint_divergence.json` | 9 | BR-ELG-014 (9) + the intake rule that decided the same borrower: BR-ELG-001 (1), 003 (1), 004 (2), 006 (1), 008 (1), 009 (2), 011 (1) |
| `BR-SVC-001-002_late_fee.json` | 150 | BR-SVC-001 (150), BR-SVC-002 (75 past grace) |
| `BR-SVC-003-007_payoff_quote_scheduled.json` | 55 | BR-SVC-003 (55), BR-SVC-004 (55), BR-SVC-006 (55), BR-SVC-007 (55), BR-SVC-005 (20 before the first due date) |
| `BR-SVC-003-007_payoff_quote_no_schedule.json` | 12 | BR-SVC-003, 004, 005, 006, 007 (12 each) |
| **23 files** | **840** | **29 distinct canonical rules** |

## 5. Verification

Run from the repo root, on a machine with Docker, the .NET SDK, Mono and `xvfb`:

```bash
docker compose up -d && ./database/setup-db.sh
dotnet build Contoso.Lending.Desktop.sln
xvfb-run -a mono tools/ParityCorpusGenerator/bin/Debug/net472/ParityCorpusGenerator.exe parity/golden
```

Results of that run for this change:

1. **Regenerated, not hand-edited.** Every file in `parity/golden/` is the generator's
   output; the old file names were deleted and rewritten by the run.
2. **Two consecutive runs are byte-identical.** The generator was run into two separate
   directories and `diff -r` reported no differences; the committed corpus is identical
   to both.
3. **No expected value changed.** Each new file was compared record-by-record against the
   corresponding pre-retag file (Phase 1 `parity-corpus-extension`, 23 files / 840 cases)
   with the ID field removed from both sides: **840/840 records identical, 0 value
   differences.** The only differences in the corpus are the file names, the `ruleId`
   string → `ruleIds` array field, and the canonical IDs inside it.
4. **Legacy behavior untouched.** No file under `src/LendingDesk/`, `database/schema.sql`,
   `database/plsql/` or `database/seed/` is modified by this change, and no preserved
   quirk was "fixed" — the payoff `MIN(BALANCE_AFTER)`/`MAX(DUE_DATE)` aggregates, the
   re-added historical late fees, the `<= 10` grace boundary, the $25 floor on negative
   payments, the duplicated pre-qualification thresholds and their divergence from the
   intake screen all remain recorded exactly as they were.

## 6. Totals

| | Count |
|---|---|
| Canonical rules in `docs/business-rules.md` | **49** |
| Corpus-covered (L2 golden records) | **29** |
| Covered by another parity level (L1 / L3 / L4), each with a stated reason above | **20** |
| **Unexplained** | **0** |

Breakdown of the 20 non-corpus rules: BR-ELG-013 (L1), BR-ELG-015 (L3+L4),
BR-PRC-007 (L1+L4), BR-PRC-008 (L1+L4), BR-AMT-003 (L4), BR-AMT-005 (L3),
BR-SVC-008 (L1+L4), BR-SVC-009 (L1+L4), BR-SVC-010 (L3+L1), BR-SVC-011 (L1+L4),
BR-DAT-001…009 (L3), BR-DAT-010 (L1).

Every ID cited by the corpus exists in the catalog, and every catalog ID appears exactly
once in §3: **one canonical ID space, 0 unexplained items.**
