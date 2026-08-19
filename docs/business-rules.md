# Business Rule Catalog — Contoso Commercial Lending Desk (legacy)

Phase 1A deliverable of the legacy-to-modern migration program. This document is a
**complete, deterministic catalog** of every business rule implemented in the legacy
system: the .NET Framework 4.7.2 WinForms fat client (`src/LendingDesk`), the Oracle
schema (`database/schema.sql`), and the in-database PL/SQL package
(`database/plsql/pkg_lending.sql`).

This is documentation only. No application behavior, code, SQL, configuration, parity
corpus or golden artifact was changed while producing it.

---

## 1. Scope and method

Every rule below was derived by exhaustive enumeration, not sampling:

1. **Every UI event handler.** All 12 `+=` event wireups in `src/LendingDesk/Forms/*.cs`
   were enumerated (Appendix A) and the logic inside each handler documented.
2. **Every method** in `src/LendingDesk/Core/*.cs` and `src/LendingDesk/Data/*.cs`
   (Appendix B).
3. **All in-database logic**: both `PKG_LENDING` functions, every constraint, default,
   sequence and index in `database/schema.sql`, plus the PL/SQL in
   `database/seed/generate_schedules.sql` — cross-checked against the **live** database
   data dictionary (`USER_SOURCE`, `USER_CONSTRAINTS`, `USER_CONS_COLUMNS`,
   `USER_TRIGGERS`, `USER_TAB_COLUMNS`, `USER_OBJECTS`) on a container built from this
   repo (Appendix D). **No triggers exist** in the live schema, and no schema drift
   between the live database and the checked-in DDL was found.
4. **All SQL embedded in C#** (Appendix C) and all settings in
   `src/LendingDesk/App.config` (Appendix E).

Behavioral observations marked *(verified live)* were obtained by executing the
PL/SQL functions against the seeded database; they are stated as observed output, not
as inference.

### ID scheme

| Prefix | Area |
|---|---|
| `BR-ELG-###` | Eligibility / underwriting decisioning |
| `BR-PRC-###` | Pricing (rate build-up, origination fee) |
| `BR-AMT-###` | Amortization (payment, schedule) |
| `BR-SVC-###` | Servicing (late fee, payoff, statements) |
| `BR-DAT-###` | Data-level rules (constraints, defaults, sequences, config) |

The IDs in this catalog are the **canonical** rule IDs of the migration: the single ID
space that the parity corpus, `docs/parity-reconciliation.md` and Phase 2 service code
cite. They were assigned in source order within each area, and `BR-PRC-001`…`BR-PRC-006`,
`BR-AMT-001`, `BR-AMT-002` are the IDs the parity corpus already used.

The corpus was authored in parallel with this catalog and its `BR-ELG-*`/`BR-SVC-*`
numbering collided with the IDs here; Phase 1E retagged the corpus onto these IDs (no
expected value changed). Every corpus record now carries a `ruleIds` **array** of the
canonical rules that case exercises, and `docs/parity-reconciliation.md` maps all 49
rules to their evidence in both directions.

### Conventions used in rule descriptions

* Source locations are `path:line` against the current `main`.
* Boundary comparisons are quoted exactly (`>=` vs `>`, `<=` vs `<`) because the
  migrated implementation must reproduce them at the boundary value, not approximately.
* C# monetary/rate rounding is `Math.Round(x, 2, MidpointRounding.AwayFromZero)`
  (half-away-from-zero). Oracle `ROUND(x, 2)` is also half-away-from-zero, so the two
  agree on ties; both are noted explicitly per rule.
* User-facing strings are quoted **verbatim**, including em dashes, `$`, punctuation and
  format specifiers (`"0.000"`, `"0.00"`, `"C2"` — note `C2` is culture-dependent).

---

## 2. Summary table

| ID | Name | Source | Parity coverage |
|---|---|---|---|
| BR-ELG-001 | Minimum loan amount $25,000 | `LoanApplicationForm.cs:83` | `BR-ELG-001-002_amount_limits.json` (36) + 2 |
| BR-ELG-002 | Maximum desk limit $5,000,000 | `LoanApplicationForm.cs:88` | `BR-ELG-001-002_amount_limits.json` (36) |
| BR-ELG-003 | Term limits by product (12..120/84/36) | `LoanApplicationForm.cs:95` | `BR-ELG-003_term_limits.json` (30) + 2 |
| BR-ELG-004 | Minimum credit score by product (640/660/620) | `LoanApplicationForm.cs:103` | `BR-ELG-004_minimum_credit_score.json` (42) + 3 |
| BR-ELG-005 | DTI computation at **base** rate | `LoanApplicationForm.cs:113` | `BR-ELG-005-006_dti_cap.json` (30) |
| BR-ELG-006 | DTI cap by product (0.40 LOC / 0.45 other) | `LoanApplicationForm.cs:115` | `BR-ELG-005-006_dti_cap.json` (30) + 3 |
| BR-ELG-007 | Collateral value required (`> 0`) | `LoanApplicationForm.cs:123` | `BR-ELG-007_collateral_required.json` (15) + 1 |
| BR-ELG-008 | LTV computation and cap (0.90/0.85/0.80) | `LoanApplicationForm.cs:128` | `BR-ELG-008_ltv_cap.json` (24) + 8 |
| BR-ELG-009 | LOC requires ≥ 2 years in business | `LoanApplicationForm.cs:137` | `BR-ELG-009_years_in_business.json` (18) + 3 |
| BR-ELG-010 | Rule evaluation order / first-failure short circuit | `LoanApplicationForm.cs:82-141` | `BR-ELG-010_rule_precedence.json` (8) |
| BR-ELG-011 | Approval outcome + persistence as `SUBMITTED` | `LoanApplicationForm.cs:143-147`, `:167-181` | `BR-ELG-011_approval_result.json` (11) + 100 approvals across the other intake files |
| BR-ELG-012 | Numeric input parsing and failure handling | `LoanApplicationForm.cs:73-80`, `:149-158` | `BR-ELG-012_numeric_validation.json` (10) |
| BR-ELG-013 | Product domain restricted to TERM/LOC/EQUIP | `LoanApplicationForm.cs:32`, `PricingForm.cs:32` | none — L1 (`docs/golden/03_loan_application_form.png`, `screen-inventory.json`) |
| BR-ELG-014 | Pre-qualification hint (duplicate of BR-ELG-004) | `BorrowerLookupForm.cs:60-70` | `BR-ELG-014_prequal_hint.json` (11), `BR-ELG-014_prequal_hint_divergence.json` (9) |
| BR-ELG-015 | Borrower search predicate | `BorrowerLookupForm.cs:43-51` | none — L4 (query, not a decision) |
| BR-PRC-001 | Base rate by product | `LoanCalculator.cs:17-26` | `BR-PRC-001_base_rate.json` (3) |
| BR-PRC-002 | Risk spread by credit score | `LoanCalculator.cs:28-35` | `BR-PRC-002_risk_spread.json` (15) |
| BR-PRC-003 | LTV adjustment | `LoanCalculator.cs:37-43` | `BR-PRC-003_ltv_adjustment.json` (12) |
| BR-PRC-004 | Relationship (deposit) discount | `LoanCalculator.cs:45-50` | `BR-PRC-004_relationship_discount.json` (8) |
| BR-PRC-005 | Priced rate build-up, floor/ceiling clamp, rounding | `LoanCalculator.cs:52-61` | `BR-PRC-005_priced_rate.json` (180) |
| BR-PRC-006 | Origination fee by product with floors/cap | `LoanCalculator.cs:63-85` | `BR-PRC-006_origination_fee.json` (30) |
| BR-PRC-007 | Unknown product type rejection | `LoanCalculator.cs:24`, `:82` | none — unreachable input (L1 combo box) |
| BR-PRC-008 | Pricing screen orchestration + blank deposits default | `PricingForm.cs:76-102` | none — L1 (`02_pricing_form.png`) + L4 |
| BR-AMT-001 | Monthly payment (annuity; zero-rate special case) | `LoanCalculator.cs:87-99` | `BR-AMT-001_monthly_payment.json` (125) |
| BR-AMT-002 | Amortization schedule construction | `LoanCalculator.cs:101-134` | `BR-AMT-002+004_amortization_schedule.json` (5) |
| BR-AMT-003 | Non-positive term rejection | `LoanCalculator.cs:89` | none — throws, no value to pin (L4) |
| BR-AMT-004 | Final-period drift absorption / early termination | `LoanCalculator.cs:114-131` | `BR-AMT-002+004_amortization_schedule.json` (5) |
| BR-AMT-005 | Second (PL/SQL) implementation of BR-AMT-001/002 | `database/seed/generate_schedules.sql:3-51` | none — L3 (`PAYMENT_SCHEDULE` checksums) |
| BR-SVC-001 | Late fee grace period (≤ 10 days ⇒ 0) | `pkg_lending.sql:26-28` | `BR-SVC-001-002_late_fee.json` (150) |
| BR-SVC-002 | Late fee 5% of payment, floor $25, cap $150 | `pkg_lending.sql:30-38` | `BR-SVC-001-002_late_fee.json` (75) |
| BR-SVC-003 | Payoff = balance + accrued interest + late fees | `pkg_lending.sql:76` | `BR-SVC-003-007_payoff_quote_*.json` (67) |
| BR-SVC-004 | Payoff balance / last-due-date derivation | `pkg_lending.sql:55-59` | `BR-SVC-003-007_payoff_quote_*.json` (67) |
| BR-SVC-005 | Pre-first-payment payoff fallback | `pkg_lending.sql:61-64` | `BR-SVC-003-007_payoff_quote_*.json` (32) |
| BR-SVC-006 | Accrued interest actual/365, floored at 0 | `pkg_lending.sql:66-69` | `BR-SVC-003-007_payoff_quote_*.json` (67) |
| BR-SVC-007 | Late-fee component of payoff (all recorded fees) | `pkg_lending.sql:71-74` | `BR-SVC-003-007_payoff_quote_*.json` (67) |
| BR-SVC-008 | Late fee screen: payment amount source | `PricingForm.cs:104-118` | none — UI wiring (L1 + L4) |
| BR-SVC-009 | Payoff quote screen: as-of date = today | `StatementsForm.cs:70-82` | none — non-deterministic `DateTime.Today` (L1 + L4) |
| BR-SVC-010 | Statement schedule retrieval | `StatementsForm.cs:45-51` | none — L3 (`PAYMENT_SCHEDULE` checksums) |
| BR-SVC-011 | Statement CSV export format and destination | `StatementsForm.cs:53-68` | none — file artifact (L1 + L4) |
| BR-DAT-001 | `BORROWER` structure, defaults, uniqueness | `schema.sql:4-12` | none — L3 (`BORROWER` checksums) |
| BR-DAT-002 | `LOAN_APPLICATION` product domain CHECK | `schema.sql:17` | none — L3 (`profile-dictionary.sql` constraints) |
| BR-DAT-003 | `LOAN_APPLICATION` defaults, nullability, DTI/LTV precision | `schema.sql:14-25` | none — L3 (`LOAN_APPLICATION` checksums) |
| BR-DAT-004 | `LOAN` structure and defaults (no product CHECK) | `schema.sql:27-38` | none — L3 (`LOAN` checksums) |
| BR-DAT-005 | `PAYMENT_SCHEDULE` composite key | `schema.sql:40-49` | none — L3 (`PAYMENT_SCHEDULE` checksums) |
| BR-DAT-006 | `PAYMENT` structure and zero defaults | `schema.sql:51-59` | none — L3 (`PAYMENT` checksums) |
| BR-DAT-007 | Referential integrity, all `NO ACTION` | `schema.sql` (5 FKs) | none — L3 (`profile-dictionary.sql` FK inventory) |
| BR-DAT-008 | Sequences and their start values | `schema.sql:61-63` | none — L3 (sequence high-water marks) |
| BR-DAT-009 | Access-path indexes | `schema.sql:65-67` | none — performance, no behavior (L3 inventory) |
| BR-DAT-010 | Configuration values and environment labelling | `App.config:3-11`, `MainForm.cs:46` | none — config, not data (L1 `01_main_form.png`) |

Parity status: **29 of the 49 canonical rules are corpus-covered** and the remaining 20
are verified at another parity level. Per-rule evidence, the reverse
corpus-file → rule mapping, and the reason for every non-corpus rule are in
`docs/parity-reconciliation.md`; `(n)` above is the number of golden records citing the
rule, and `+ n` records in other files that also exercise it.

---

## 3. Eligibility rules (BR-ELG)

All eligibility rules live in the `btnSubmit_Click` handler code-behind
(`src/LendingDesk/Forms/LoanApplicationForm.cs:69-159`), preceded by the comment
*"eligibility rules below were transcribed from the 2011 credit policy binder.
Underwriting owns these numbers."* (`:67-68`). Every failure path calls `Reject(...)`
(`:161-165`), which sets the result label fore colour to `Color.Firebrick` and the text
to `"DECLINED\n"` + reason, and returns without persisting anything.

### BR-ELG-001 — Minimum loan amount

* **Source:** `src/LendingDesk/Forms/LoanApplicationForm.cs:83-87`
* **Logic:** `if (amount < 25000m)` ⇒ decline. Exactly `25000.00` is **accepted**.
* **Message (verbatim):** `Loan amount below $25,000 minimum.`
* **Notes:** applies to all products; no product-specific minimum exists. Negative
  amounts are caught by this rule (there is no separate positivity check).

### BR-ELG-002 — Maximum desk limit

* **Source:** `src/LendingDesk/Forms/LoanApplicationForm.cs:88-92`
* **Logic:** `if (amount > 5000000m)` ⇒ decline. Exactly `5000000.00` is **accepted**.
* **Message (verbatim):** `Loan amount exceeds $5,000,000 desk limit; refer to Credit Committee.`

### BR-ELG-003 — Term limits by product

* **Source:** `src/LendingDesk/Forms/LoanApplicationForm.cs:95-100`
* **Logic:**
  `maxTerm = product == "EQUIP" ? 84 : (product == "TERM" ? 120 : 36)`, then
  `if (termMonths < 12 || termMonths > maxTerm)` ⇒ decline.
  | Product | Min term | Max term |
  |---|---|---|
  | TERM | 12 | 120 |
  | EQUIP | 12 | 84 |
  | LOC | 12 | 36 |
  Boundaries 12 and `maxTerm` are inclusive/accepted.
* **Message (verbatim, interpolated):** `Term must be between 12 and {maxTerm} months for product {product}.`
* **Quirk:** the `36` branch is the *else* of the ternary, so **any** product value that
  is not `EQUIP` or `TERM` (not only `LOC`) gets a 36-month cap. Unreachable from the UI
  today because the product list is fixed (BR-ELG-013), but it is the effective default
  if the domain is ever extended.

### BR-ELG-004 — Minimum credit score by product

* **Source:** `src/LendingDesk/Forms/LoanApplicationForm.cs:103-110`
* **Logic:** `minScore = 640;` then `if (product == "LOC") minScore = 660;` then
  `if (product == "EQUIP") minScore = 620;` then `if (creditScore < minScore)` ⇒ decline.
  | Product | Minimum score (inclusive) |
  |---|---|
  | TERM (and any unknown product) | 640 |
  | LOC | 660 |
  | EQUIP | 620 |
* **Message (verbatim, interpolated):** `Credit score {creditScore} below product minimum of {minScore}.`
* **Duplicated in:** `BorrowerLookupForm.cs:65-68` — see BR-ELG-014 and §7.

### BR-ELG-005 — DTI computation (at base rate, not priced rate)

* **Source:** `src/LendingDesk/Forms/LoanApplicationForm.cs:113-114`
* **Logic:**
  `estPayment = LoanCalculator.MonthlyPayment(amount, LoanCalculator.GetBaseRate(product), termMonths)`
  then `dti = (monthlyDebt + estPayment) / (annualIncome / 12m)`.
* **Notes / quirks:**
  * The payment used for DTI is priced at the **product base rate only**
    (BR-PRC-001) — the risk spread, LTV adjustment and relationship discount
    (BR-PRC-002…004) are **not** applied. A borrower is therefore assessed on a payment
    that is lower than the payment they will actually be offered whenever the priced
    rate exceeds the base rate. This is load-bearing behavior and is reproduced by the
    approval message (BR-ELG-011).
  * No rounding is applied to `dti` at comparison time; it is a full-precision
    `decimal` quotient. It is rounded to 4 decimals only on persistence
    (`Math.Round(dti, 4)`, `:179`).
  * `annualIncome == 0` produces a `decimal` divide-by-zero at `:114`, which is not
    caught by the `FormatException` handler and falls through to the generic handler
    (`:154-158`), surfacing as a message box titled `Error` with text
    `"Unexpected error: " + ex.Message`. Negative income yields a negative DTI, which
    passes BR-ELG-006.

### BR-ELG-006 — DTI cap by product

* **Source:** `src/LendingDesk/Forms/LoanApplicationForm.cs:115-120`
* **Logic:** `maxDti = product == "LOC" ? 0.40m : 0.45m;` then `if (dti > maxDti)` ⇒
  decline. Equality (`dti == maxDti`) is **accepted**.
* **Message (verbatim):** `"DTI " + dti.ToString("0.000") + " exceeds maximum " + maxDti.ToString("0.00") + "."`
  — e.g. `DTI 0.462 exceeds maximum 0.45.` Note the displayed DTI is rounded to 3
  decimals for display only; the comparison uses the unrounded value, so a DTI that
  displays as `0.450` can still be declined.

### BR-ELG-007 — Collateral value required

* **Source:** `src/LendingDesk/Forms/LoanApplicationForm.cs:123-127`
* **Logic:** `if (collateral <= 0m)` ⇒ decline (zero and negative both rejected).
* **Message (verbatim):** `Collateral value required.`

### BR-ELG-008 — LTV computation and cap by product

* **Source:** `src/LendingDesk/Forms/LoanApplicationForm.cs:128-134`
* **Logic:** `ltv = amount / collateral;`
  `maxLtv = product == "TERM" ? 0.90m : (product == "EQUIP" ? 0.85m : 0.80m);`
  then `if (ltv > maxLtv)` ⇒ decline. Equality is **accepted**.
  | Product | Max LTV |
  |---|---|
  | TERM | 0.90 |
  | EQUIP | 0.85 |
  | LOC (and any unknown product) | 0.80 |
* **Message (verbatim):** `"LTV " + ltv.ToString("0.000") + " exceeds maximum " + maxLtv.ToString("0.00") + " for " + product + "."`
* **Notes:** LTV here is *loan amount / collateral value* and is unrounded at comparison
  time; it is rounded to 4 decimals on persistence (`:180`). These caps are entirely
  independent of the pricing LTV bands (BR-PRC-003), which use different breakpoints
  (0.60/0.75/0.85).

### BR-ELG-009 — LOC operating-history requirement

* **Source:** `src/LendingDesk/Forms/LoanApplicationForm.cs:137-141`
* **Logic:** `if (product == "LOC" && yearsInBusiness < 2)` ⇒ decline. Exactly 2 years
  is accepted. `YEARS_IN_BUSINESS` is not checked for TERM or EQUIP.
* **Message (verbatim):** `Lines of credit require at least 2 years in business.`
* **Note:** the value is typed into the form, **not** read from
  `BORROWER.YEARS_IN_BUSINESS`; the two can disagree with no reconciliation.

### BR-ELG-010 — Evaluation order and first-failure short circuit

* **Source:** `src/LendingDesk/Forms/LoanApplicationForm.cs:82-141`
* **Logic:** rules are evaluated strictly in this order, each returning immediately on
  failure so that **only the first violated rule is reported**:
  1. BR-ELG-001 minimum amount
  2. BR-ELG-002 maximum amount
  3. BR-ELG-003 term limits
  4. BR-ELG-004 minimum credit score
  5. BR-ELG-005/006 DTI
  6. BR-ELG-007 collateral present
  7. BR-ELG-008 LTV
  8. BR-ELG-009 LOC years in business
* **Migration constraint:** the modern implementation must preserve both the order and
  the single-reason output if decline reasons are to remain parity-comparable; a
  "collect all violations" redesign changes observable behavior.

### BR-ELG-011 — Approval outcome and persistence

* **Source:** `src/LendingDesk/Forms/LoanApplicationForm.cs:143-147` and
  `SaveApplication` at `:167-181`
* **Logic:** when all rules pass, the application row is inserted **first**
  (BR-ELG-011a) and the success message rendered afterwards. Insert:
  `INSERT INTO LOAN_APPLICATION (APP_ID, BORROWER_ID, PRODUCT_TYPE, AMOUNT, TERM_MONTHS, CREDIT_SCORE, DTI, LTV, STATUS, CREATED_AT)
   VALUES (SEQ_LOAN_APPLICATION.NEXTVAL, :bid, :prod, :amt, :term, :score, :dti, :ltv, 'SUBMITTED', SYSDATE)`
  with `DTI = Math.Round(dti, 4)`, `LTV = Math.Round(ltv, 4)` (the default
  `MidpointRounding.ToEven`, i.e. banker's rounding — note this differs from the
  away-from-zero rounding used everywhere else, see §8), `STATUS` hard-coded `'SUBMITTED'`, `CREATED_AT` =
  database `SYSDATE`.
* **Message (verbatim, `Color.DarkGreen`):**
  `"APPROVED FOR UNDERWRITING\nDTI: " + dti.ToString("0.000") + "   LTV: " + ltv.ToString("0.000") + "\nEst. payment at base rate: " + estPayment.ToString("C2")`
* **Notes / quirks:**
  * `Borrower ID` is parsed **inside** `SaveApplication` (`:174`), i.e. *after* all
    eligibility rules have run and only on the approval path. A non-numeric borrower ID
    therefore produces the invalid-numbers validation box (BR-ELG-012) only after a
    full successful underwriting pass, and a non-existent borrower ID fails on the
    foreign key (BR-DAT-007) and surfaces via the generic error handler.
  * There is no transaction spanning the insert and the display; `OracleDb.Execute`
    opens and closes its own connection with implicit commit semantics per statement.
  * No `LOAN` row and no `PAYMENT_SCHEDULE` rows are created by the client; funding is
    outside this application's scope (the seeded `LOAN` rows have no in-app writer).

### BR-ELG-012 — Numeric input parsing and failure handling

* **Source:** `src/LendingDesk/Forms/LoanApplicationForm.cs:73-80` (parsing),
  `:149-158` (handlers)
* **Logic:** all inputs are parsed with `decimal.Parse` / `int.Parse` using the
  **current culture** (no `InvariantCulture`, no `TryParse`, no range validation, no
  empty-field check). Fields parsed, in order: Product (combo), Amount, Term, Annual
  Income, Monthly Debt Svc, Credit Score, Collateral Value, Years in Business.
  A `FormatException` produces a `MessageBoxIcon.Warning` box, caption `Validation`,
  text `One or more fields contain invalid numbers.`; any other exception produces a
  `MessageBoxIcon.Error` box, caption `Error`, text `"Unexpected error: " + ex.Message`.
* **Quirks:** an out-of-range numeric (e.g. a 40-digit amount) raises
  `OverflowException`, not `FormatException`, so it is reported as an *unexpected error*
  rather than a validation warning. Culture-sensitive parsing means the same keystrokes
  can mean different amounts on differently-configured workstations
  (`1.234` = one-point-two-three-four or one-thousand-two-hundred-thirty-four).

### BR-ELG-013 — Product domain

* **Source:** `src/LendingDesk/Forms/LoanApplicationForm.cs:31-33`,
  `src/LendingDesk/Forms/PricingForm.cs:31-33`
* **Logic:** product is a `DropDownList`-style `ComboBox` (free text impossible) whose
  items are exactly `TERM`, `LOC`, `EQUIP`, with `SelectedIndex = 0` ⇒ **TERM is the
  default** on both screens. Enforced again in the database by BR-DAT-002 for
  `LOAN_APPLICATION` (but *not* for `LOAN`).

### BR-ELG-014 — Pre-qualification hint (duplicate of BR-ELG-004)

* **Source:** `src/LendingDesk/Forms/BorrowerLookupForm.cs:54-76`
  (`grid.SelectionChanged` handler, wired at `:32`)
* **Logic:** on grid row selection, `score = Convert.ToInt32(row.Cells["CREDIT_SCORE"].Value)`,
  then:
  | Condition | `prequal` value (verbatim) |
  |---|---|
  | `score >= 660` | `TERM, LOC, EQUIP` |
  | `score >= 640` | `TERM, EQUIP` |
  | `score >= 620` | `EQUIP only` |
  | otherwise | `None — refer to special assets` (em dash U+2014) |
  Label text is `"Pre-qualified products: " + prequal`.
* **In-code warning (verbatim):** *"Pre-qualification hint. NB: same thresholds as the
  application screen — keep in sync manually! (copied 2016-03, see LEND-3987)"*
* **Divergence analysis (see §7):** the three score thresholds are numerically
  **consistent** with BR-ELG-004 today (660 = LOC min, 640 = TERM min, 620 = EQUIP min),
  but they are a hand-maintained second copy. The behavioral divergence is that the hint
  applies **only** the credit-score rule: it reports `LOC` as pre-qualified for any
  borrower scoring ≥ 660 while ignoring BR-ELG-009 (2 years in business), even though
  `YEARS_IN_BUSINESS` is displayed in the very same grid row. It also ignores amount,
  term, DTI and LTV rules entirely. Example from seed data: borrower 8
  `HARBORLIGHT MARINE SERVICES` (score 664, 6 years) is shown all three products;
  a hypothetical ≥ 660-scoring borrower with 1 year in business would also be shown
  `LOC` and would then be declined by BR-ELG-009 on the application screen.
* **Quirk:** the handler wraps everything in `try { } catch { }` with an empty catch
  (`:72-75`) that blanks the label — a null/non-numeric `CREDIT_SCORE` silently produces
  no hint rather than an error. `SelectionChanged` also fires during data binding, so
  the hint can be computed more than once per user action.

### BR-ELG-015 — Borrower search predicate

* **Source:** `src/LendingDesk/Forms/BorrowerLookupForm.cs:41-52`
* **Logic:** `term = "%" + txtSearch.Text.Trim().ToUpperInvariant() + "%"`, then
  `WHERE UPPER(B.LEGAL_NAME) LIKE :term OR B.TAX_ID LIKE :term`, ordered by
  `B.LEGAL_NAME`. Result columns include a correlated
  `(SELECT COUNT(*) FROM LOAN L WHERE L.BORROWER_ID = B.BORROWER_ID) AS ACTIVE_LOANS`.
* **Quirks:**
  * `ACTIVE_LOANS` counts **all** `LOAN` rows for the borrower regardless of
    `LOAN.STATUS`, so a paid-off or cancelled loan still counts as "active".
  * The search term is uppercased before being matched against `TAX_ID` (harmless for
    the seeded `84-xxxxxxx` format, but it means tax IDs are matched case-insensitively
    only by accident of formatting).
  * Wildcards typed by the user (`%`, `_`) are **not** escaped, so they act as
    wildcards; an empty search box matches every borrower.

---

## 4. Pricing rules (BR-PRC)

Implemented in `src/LendingDesk/Core/LoanCalculator.cs`. Class-level warning
(verbatim, `:6-10`): *"Pricing and amortization calculations. Originally written by the
lending operations team in 2009; do not change rounding behavior without sign-off from
Finance (see ticket LEND-4471)."* Base-rate comment (`:16`): *"Base rates last reviewed
2014-06-30 per pricing committee memo."*

Constants: `RateFloor = 4.00m` (`:13`), `RateCeiling = 12.50m` (`:14`).

### BR-PRC-001 — Base rate by product

* **Source:** `src/LendingDesk/Core/LoanCalculator.cs:17-26`
* **Logic:** `TERM` ⇒ `6.50`, `LOC` ⇒ `7.25`, `EQUIP` ⇒ `6.90`; anything else throws
  (BR-PRC-007). Exact `switch` on the case-sensitive string.
* **Parity:** `parity/golden/BR-PRC-001_base_rate.json` (3 records).

### BR-PRC-002 — Risk spread by credit score

* **Source:** `src/LendingDesk/Core/LoanCalculator.cs:28-35`
* **Logic:** first match wins, all comparisons `>=`:
  | Condition | Spread (pp) |
  |---|---|
  | `creditScore >= 760` | `0.00` |
  | `creditScore >= 720` | `0.35` |
  | `creditScore >= 680` | `0.85` |
  | `creditScore >= 640` | `1.60` |
  | else (`< 640`) | `2.75` |
  No upper bound or sanity check on the score (e.g. 9999 ⇒ 0.00).
* **Parity:** `BR-PRC-002_risk_spread.json`, boundaries 639/640/641, 679/680/681,
  719/720/721, 759/760/761 plus 300/550/850.

### BR-PRC-003 — LTV adjustment

* **Source:** `src/LendingDesk/Core/LoanCalculator.cs:37-43`
* **Logic:** first match wins, all comparisons `<=`:
  | Condition | Adjustment (pp) |
  |---|---|
  | `ltv <= 0.60` | `-0.15` |
  | `ltv <= 0.75` | `0.00` |
  | `ltv <= 0.85` | `+0.40` |
  | else (`> 0.85`) | `+0.90` |
  Note the asymmetry with BR-PRC-002: bands here are **upper-inclusive**, so `0.60`
  earns the discount and `0.61` does not. Negative or zero LTV also earns `-0.15`;
  LTV > 1 is priced at `+0.90` with no cap.
* **Parity:** `BR-PRC-003_ltv_adjustment.json`, boundaries 0.59/0.60/0.61,
  0.74/0.75/0.76, 0.84/0.85/0.86 plus 0.10/0.95/1.00.

### BR-PRC-004 — Relationship (deposit) discount

* **Source:** `src/LendingDesk/Core/LoanCalculator.cs:45-50`
* **Logic:** `depositBalance >= 250000` ⇒ `0.25`; else `>= 100000` ⇒ `0.10`;
  else `0.00`. Subtracted from the rate in BR-PRC-005.
* **Parity:** `BR-PRC-004_relationship_discount.json`, boundaries 99999.99 / 100000 /
  100000.01 / 249999.99 / 250000.
* **Note:** the deposit balance is typed into the pricing screen; it is **not** read
  from `BORROWER.DEPOSIT_BALANCE` (which is displayed on the lookup screen). No
  reconciliation exists between the two.

### BR-PRC-005 — Priced rate build-up, clamp and rounding

* **Source:** `src/LendingDesk/Core/LoanCalculator.cs:52-61`
* **Logic, in exact order:**
  1. `rate = GetBaseRate(product) + GetRiskSpread(score) + GetLtvAdjustment(ltv) - GetRelationshipDiscount(deposits)`
  2. `if (rate < RateFloor) rate = RateFloor;` — floor `4.00`
  3. `if (rate > RateCeiling) rate = RateCeiling;` — ceiling `12.50`
  4. `return Math.Round(rate, 2, MidpointRounding.AwayFromZero);`
* **Boundary semantics:** clamping is strict (`<` / `>`), so exactly 4.00 or 12.50 pass
  through unmodified; the clamp is applied **before** rounding.
* **Parity:** `BR-PRC-005_priced_rate.json` — 180 records (3 products × 5 scores ×
  4 LTVs × 3 deposit levels); observed range 6.10 … 10.90, i.e. **neither the floor nor
  the ceiling is exercised by the corpus**. Migration must not infer the clamp from the
  corpus alone.
* **Note:** the relationship discount is the only negative-signed term, and it is
  subtracted after the additive terms; since all four inputs are 2-decimal constants,
  step 4 is arithmetically a no-op today but must be preserved for parity if any
  component ever gains more precision.

### BR-PRC-006 — Origination fee

* **Source:** `src/LendingDesk/Core/LoanCalculator.cs:63-85`
* **Logic:** rate applied to the loan amount, rounded to cents away-from-zero, then
  product-specific floor and (TERM only) cap:
  | Product | Rate | Floor | Cap |
  |---|---|---|---|
  | TERM | `0.0100` (1.00%) | `$500` | **`$25,000`** |
  | LOC | `0.0075` (0.75%) | `$350` | **none** |
  | EQUIP | `0.0125` (1.25%) | `$500` | **none** |
  Unknown product throws (BR-PRC-007). Floors/caps use strict `<` / `>`.
* **Parity:** `BR-PRC-006_origination_fee.json` (30 records). Evidence of the
  asymmetric cap at amount `5,000,000`: TERM ⇒ `25000.00` (capped), LOC ⇒ `37500.00`,
  EQUIP ⇒ `62500.00`. Rounding evidence: EQUIP at `46666` ⇒ `583.33`, at `46667` ⇒
  `583.34`.
* **Quirk (must preserve):** only TERM has an upper cap. LOC and EQUIP fees grow
  without limit up to the desk limit. This looks like an omission but is observable,
  corpus-locked behavior.

### BR-PRC-007 — Unknown product type rejection

* **Source:** `src/LendingDesk/Core/LoanCalculator.cs:24` and `:82`
* **Logic:** `throw new ArgumentException("Unknown product type: " + productType)` from
  both `GetBaseRate` and `CalcOriginationFee`. Reaches the user as
  `"Unexpected error: Unknown product type: X"` (application screen) or is unhandled by
  `btnPrice_Click`, which only catches `FormatException` (pricing screen).

### BR-PRC-008 — Pricing screen orchestration

* **Source:** `src/LendingDesk/Forms/PricingForm.cs:76-102` (`btnPrice_Click`, wired at
  `:42`)
* **Logic:** parses Product, Amount, Term, Credit Score, LTV and Deposit Balance;
  `deposits` defaults to `0m` when the box is blank or whitespace (`:85`) — the **only**
  optional numeric input in the application. Then:
  `rate = PriceRate(...)`; `fee = CalcOriginationFee(amount, product)`;
  `payment = MonthlyPayment(amount, rate, termMonths)`;
  `grid.DataSource = BuildSchedule(amount, rate, termMonths)`.
* **Labels (verbatim):** `"Rate: " + rate.ToString("0.00") + " %"`,
  `"Origination fee: " + fee.ToString("C2")`,
  `"Monthly payment: " + payment.ToString("C2")`.
* **Quirks:**
  * The pricing screen enforces **no** eligibility rule: any amount, term, score or LTV
    can be priced (e.g. LTV `2.5` prices at `+0.90`, a 1-month term is accepted here but
    rejected by BR-ELG-003). Pricing and eligibility are independent surfaces.
  * The monthly payment shown here uses the **priced** rate, whereas the estimate on the
    application screen uses the **base** rate (BR-ELG-005) — the same borrower sees two
    different payments for the same loan.
  * Only `FormatException` is caught (`:97`); an unknown product or non-positive term
    (BR-AMT-003) propagates as an unhandled WinForms exception.

---

## 5. Amortization rules (BR-AMT)

### BR-AMT-001 — Monthly payment

* **Source:** `src/LendingDesk/Core/LoanCalculator.cs:87-99`
* **Logic:**
  1. `if (termMonths <= 0) throw` — BR-AMT-003.
  2. **Zero-rate special case:** `if (annualRatePct == 0m) return Math.Round(principal / termMonths, 2, MidpointRounding.AwayFromZero);`
  3. Otherwise `i = annualRatePct / 100m / 12m` (full `decimal` precision, not rounded),
     `pow = (decimal)Math.Pow((double)(1m + i), termMonths)` — **exponentiation goes
     through IEEE-754 `double`** — and
     `payment = principal * i * pow / (pow - 1m)`, returned as
     `Math.Round(payment, 2, MidpointRounding.AwayFromZero)`.
* **In-code note (verbatim, `:94-95`):** *"(1+i)^n via double is what the original VB6
  code did; kept for penny-for-penny compatibility with historical statements."*
* **Parity:** `BR-AMT-001_monthly_payment.json` — 125 records (5 principals × 5 rates
  including `0` × 5 terms).
* **Migration constraint:** the `decimal → double → decimal` round-trip is
  **load-bearing**. A pure-decimal or `Math.Pow`-free reimplementation may differ by a
  cent on some inputs; parity must be checked against the corpus, not derived
  analytically.

### BR-AMT-002 — Amortization schedule

* **Source:** `src/LendingDesk/Core/LoanCalculator.cs:101-134`
* **Logic:** `payment = MonthlyPayment(principal, annualRatePct, termMonths)`,
  `i = annualRatePct / 100m / 12m`, `balance = principal`; then for
  `period = 1 .. termMonths`:
  1. `interest = Math.Round(balance * i, 2, MidpointRounding.AwayFromZero)` — interest
     is rounded to cents **every period**, and the rounded value feeds the next
     iteration's balance (rounding is cumulative, not recomputed from a closed form).
  2. `principalPortion = payment - interest`, `actualPayment = payment`.
  3. Final-period / early-termination handling — BR-AMT-004.
  4. `balance -= principalPortion`.
  5. Row appended with `Period`, `Payment = Math.Round(actualPayment, 2, AwayFromZero)`,
     `Interest` (already rounded), `Principal = Math.Round(principalPortion, 2, AwayFromZero)`,
     `Balance = Math.Round(balance, 2, AwayFromZero)`.
  6. `if (balance <= 0m) break;`
* **Output shape:** `AmortizationRow` (`:137-144`) with exactly those five properties;
  the grid column order on screen is that property order.
* **Parity:** `BR-AMT-002+004_amortization_schedule.json` — 5 full schedules
  (100000/6.50/60, 450000/7.25/84, 25000/12.50/12, 820000/6.35/120, 50000/0/36).
* **Note:** there are no dates in the C# schedule; due dates exist only in the database
  copy (BR-AMT-005 / BR-DAT-005).

### BR-AMT-003 — Non-positive term rejection

* **Source:** `src/LendingDesk/Core/LoanCalculator.cs:89`
* **Logic:** `if (termMonths <= 0) throw new ArgumentException("termMonths must be positive")`.
  Message verbatim: `termMonths must be positive`.

### BR-AMT-004 — Final-period drift absorption and early termination

* **Source:** `src/LendingDesk/Core/LoanCalculator.cs:114-131`
* **Logic:** `if (period == termMonths || principalPortion >= balance)` (note `>=`):
  `principalPortion = balance; actualPayment = balance + interest;` — the final payment
  is whatever clears the balance plus that period's interest, so it usually differs
  from the level payment by a few cents (corpus evidence: 450000/7.25/84 ⇒ periods
  1-83 `6846.83`, period 84 `6847.19`).
  The loop then `break`s once `balance <= 0m`, so a schedule can be **shorter** than
  `termMonths` when the principal portion overtakes the balance early.
* **Migration constraint:** both the `>=` (not `>`) comparison and the
  `break`-on-non-positive-balance are observable in the corpus and in
  `PAYMENT_SCHEDULE` row counts.

### BR-AMT-005 — Second implementation of the amortization rules in PL/SQL

* **Source:** `database/seed/generate_schedules.sql:3-51` (anonymous block with a nested
  `build_schedule` procedure, executed by `database/setup-db.sh` for every `LOAN` row)
* **Logic:** a line-for-line re-implementation of BR-AMT-001/002/004 in PL/SQL:
  `v_i := v_rate / 100 / 12`; zero-rate special case `ROUND(v_principal / v_term, 2)`;
  otherwise `ROUND(v_principal * v_i * POWER(1 + v_i, v_term) / (POWER(1 + v_i, v_term) - 1), 2)`;
  per-period `ROUND(v_balance * v_i, 2)`; the same
  `IF p = v_term OR v_princ_part >= v_balance` final-payment absorption; the same
  `EXIT WHEN v_balance <= 0`. It additionally assigns due dates as
  `ADD_MONTHS(v_funded, p)` — i.e. **period 1 is due one month after `FUNDED_DATE`** —
  which has no C# counterpart.
* **Divergence risk (documented, not fixed):** Oracle `POWER` computes in native
  `NUMBER` (decimal) arithmetic whereas C# routes the same exponentiation through
  `double` (BR-AMT-001). The two implementations are therefore not guaranteed
  bit-identical in general. *(Verified live)* for the seeded loan 1
  (450000 / 7.25% / 84) the database rows match the golden `BR-AMT-002` record exactly
  at periods 1, 2, 83 and 84 — so no divergence is observable on the seeded data, but
  the migration must treat "DB schedule" and "client schedule" as two sources that can
  drift, and pick one as authoritative.

---

## 6. Servicing rules (BR-SVC)

In-database logic lives in `PKG_LENDING` (`database/plsql/pkg_lending.sql`), header
comment (verbatim): *"PKG_LENDING: business logic living in the database (legacy
pattern). Late fee policy per 2013 servicing agreement; payoff quote per note terms."*
*(Verified live: the package and package body are the only PL/SQL objects in the schema
and both are `VALID`; there are no triggers — Appendix D.)*

### BR-SVC-001 — Late fee grace period

* **Source:** `database/plsql/pkg_lending.sql:26-28` (`PKG_LENDING.CALC_LATE_FEE`)
* **Logic:** `IF p_days_late <= 10 THEN RETURN 0; END IF;` — 10 days late is still free,
  11 days late is charged. *(Verified live: `CALC_LATE_FEE(1000, 10) = 0`,
  `CALC_LATE_FEE(1000, 11) = 50`.)*
* **Quirks (verified live):**
  * `p_days_late = NULL` ⇒ the `NULL <= 10` test is unknown, execution falls through and
    a fee **is** charged (`CALC_LATE_FEE(1000, NULL) = 50`).
  * Negative days late are treated as within grace (`CALC_LATE_FEE(1000, -5) = 0`).
  * `p_payment_amt = NULL` ⇒ returns `NULL` (no `NVL` guard).

### BR-SVC-002 — Late fee amount

* **Source:** `database/plsql/pkg_lending.sql:30-38`
* **Logic:** `v_fee := ROUND(p_payment_amt * 0.05, 2);` then
  `IF v_fee < 25 THEN v_fee := 25; ELSIF v_fee > 150 THEN v_fee := 150; END IF;`
  — 5% of the payment, floor `$25`, cap `$150`, Oracle `ROUND` (half away from zero).
  Rule comment (verbatim, `:19`): *"BR: 10-day grace period; then 5% of payment,
  minimum $25, capped at $150."*
* **Boundaries:** payments below `$500` hit the floor; payments above `$3,000` hit the
  cap. *(Verified live: `CALC_LATE_FEE(100, 11) = 25`, `CALC_LATE_FEE(5000, 11) = 150`,
  `CALC_LATE_FEE(1012.5, 11) = 50.63` — confirming half-away-from-zero on the tie.)*
* **Quirk (verified live):** a **negative** payment amount yields a **positive $25**
  fee (`CALC_LATE_FEE(-1000, 11) = 25`), because the floor test is applied to the signed
  value.
* **Consistency with seed data:** `PAYMENT` row 90002 (payment `3563.79`, 14 days late)
  carries `LATE_FEE = 150.00` = the cap; row 90001 (3 days late) carries `0.00`.

### BR-SVC-003 — Payoff quote total

* **Source:** `database/plsql/pkg_lending.sql:43-77` (`PKG_LENDING.GET_PAYOFF_AMOUNT`),
  total at `:76`
* **Logic:** `RETURN ROUND(v_balance + v_accrued + v_late_fees, 2);`
  Rule comment (verbatim, `:41-42`): *"BR: payoff = remaining principal + accrued
  interest since last due date (actual/365 simple interest) + unpaid late fees."*
* **Error behavior (verified live):** for a non-existent `p_loan_id` the first
  `SELECT ... INTO` raises `NO_DATA_FOUND`. Called from PL/SQL (which is how
  `OracleDb.GetPayoffAmount` invokes it, via `CommandType.StoredProcedure`) this
  propagates as `ORA-01403: no data found` and reaches the user as the message box
  `Payoff lookup failed: ...`; called from a plain SQL `SELECT`, Oracle swallows
  `NO_DATA_FOUND` and the function yields `NULL`. Any reporting query built on this
  function therefore silently returns `NULL` where the client errors.

### BR-SVC-004 — Balance and last-due-date derivation

* **Source:** `database/plsql/pkg_lending.sql:53-59`
* **Logic:** the note rate is read from `LOAN.ANNUAL_RATE`, then
  `SELECT MIN(PS.BALANCE_AFTER), MAX(PS.DUE_DATE) INTO v_balance, v_last_due
   FROM PAYMENT_SCHEDULE PS WHERE PS.LOAN_ID = p_loan_id AND PS.DUE_DATE <= p_as_of;`
* **Quirk (must preserve):** the balance is the **minimum** `BALANCE_AFTER` among
  elapsed periods, not the balance of the period identified by `MAX(DUE_DATE)`. The two
  aggregates are independent. They coincide only because a scheduled balance decreases
  monotonically; if a schedule ever contained a non-monotonic balance (interest-only
  period, re-amortization, negative amortization) the quote would silently use the wrong
  balance. *(Verified live, loan 2 as of today: `MIN(BALANCE_AFTER) = 20866.55` for
  `MAX(DUE_DATE) = 2026-08-01`.)*
* **Quirk:** the quote is driven entirely by the **schedule**, never by the `PAYMENT`
  table — actual payments made (or missed) do not affect the balance. A borrower who has
  paid nothing gets the same payoff figure as one who is current.
* **Quirk (verified live):** once the final scheduled period has elapsed
  `MIN(BALANCE_AFTER)` is `0`, so a matured loan quotes a payoff of `0`
  (`GET_PAYOFF_AMOUNT(4, DATE '2099-01-01') = 0`) regardless of what is actually owed.

### BR-SVC-005 — Pre-first-payment fallback

* **Source:** `database/plsql/pkg_lending.sql:61-64`
* **Logic:** `IF v_balance IS NULL` (no scheduled period has come due yet) then
  `v_balance := LOAN.PRINCIPAL` and `v_last_due := LOAN.FUNDED_DATE`, so interest
  accrues from the funding date.
* *(Verified live: `GET_PAYOFF_AMOUNT(2, DATE '2022-02-01')` — the funding date of
  loan 2 — returns `175150`, i.e. principal `175000` + accrued `0` + late fees `150`.)*

### BR-SVC-006 — Accrued interest

* **Source:** `database/plsql/pkg_lending.sql:66-69`
* **Logic:**
  `v_accrued := ROUND(v_balance * (v_rate / 100) * (p_as_of - v_last_due) / 365, 2);`
  then `IF v_accrued < 0 THEN v_accrued := 0; END IF;` — simple interest, **actual/365**
  day count, never negative (a back-dated as-of date accrues nothing rather than
  crediting interest).
* **Quirk (verified live):** `p_as_of - v_last_due` is a `DATE` difference in **days
  including the fractional time component**. Called from the client with
  `DateTime.Today` (midnight) the day count is a whole number, but a caller passing
  `SYSDATE` gets fractional-day interest — the same loan quotes differently depending on
  the time of day the caller uses. Leap years are ignored (fixed 365 denominator).

### BR-SVC-007 — Late-fee component of the payoff

* **Source:** `database/plsql/pkg_lending.sql:71-74`
* **Logic:** `SELECT NVL(SUM(P.LATE_FEE), 0) INTO v_late_fees FROM PAYMENT P WHERE P.LOAN_ID = p_loan_id;`
* **Quirk (must preserve — likely a defect):** `PAYMENT.LATE_FEE` records the fee
  attached to a payment that was **already made**, and there is no "paid/unpaid" flag on
  the column. The payoff therefore adds back **every late fee ever assessed** on the
  loan for its whole life, even though the package comment says *"unpaid late fees"*.
  *(Verified live: loan 2 has a single historical `LATE_FEE = 150.00` from a payment
  made in April 2022, and every payoff quote for loan 2 — including one dated at the
  funding date — is inflated by exactly `150.00`.)* Fees are also not filtered by
  `p_as_of`, so a quote back-dated before a fee was assessed still includes it.

### BR-SVC-008 — Late fee screen: payment amount source

* **Source:** `src/LendingDesk/Forms/PricingForm.cs:104-118` (`btnLateFee_Click`, wired
  at `:54`)
* **Logic:** `payment = decimal.Parse(txtAmount.Text)` — the **Loan Amount** box — and
  `days = int.Parse(txtLateDays.Text)`, passed to `OracleDb.CalcLateFee` (a real
  round-trip to `PKG_LENDING.CALC_LATE_FEE`). Result label:
  `"Late fee: " + fee.ToString("C2")`. Failures show
  `"Late fee lookup failed: " + ex.Message` with caption `Error`.
* **Quirk (documented in code, verbatim, `:108`):**
  *"// yes, reuses amount box; known quirk LEND-5102"*. Because the loan amount (≥ $25,000
  by BR-ELG-001) is used as the *payment* amount, the screen effectively always displays
  the `$150` cap for any `days > 10`. The rule itself (BR-SVC-002) is correct; the
  screen's input plumbing is not.

### BR-SVC-009 — Payoff quote screen

* **Source:** `src/LendingDesk/Forms/StatementsForm.cs:70-82` (`btnPayoff_Click`, wired
  at `:31`), calling `OracleDb.GetPayoffAmount` (`Data/OracleDb.cs:71-84`)
* **Logic:** as-of date is always `DateTime.Today` — the workstation's local date, not a
  database date and not user-selectable; there is no back-dating or forward-quoting UI.
  Label: `"Payoff as of " + DateTime.Today.ToShortDateString() + ": " + payoff.ToString("C2")`
  (both the date format and the currency format are culture-dependent). Errors show
  `"Payoff lookup failed: " + ex.Message` with caption `Error`.

### BR-SVC-010 — Statement schedule retrieval

* **Source:** `src/LendingDesk/Forms/StatementsForm.cs:45-51` (`btnLoad_Click`, wired at
  `:27`)
* **Logic:**
  `SELECT PERIOD_NO, DUE_DATE, PAYMENT_AMT, INTEREST_AMT, PRINCIPAL_AMT, BALANCE_AFTER FROM PAYMENT_SCHEDULE WHERE LOAN_ID = :id ORDER BY PERIOD_NO`
  with `:id = int.Parse(txtLoanId.Text)`. The displayed schedule is the **stored**
  schedule (BR-AMT-005), never recomputed by the client.
* **Quirk:** the parse is not guarded — a blank or non-numeric Loan ID raises an
  unhandled `FormatException` (this handler has no `try/catch`, unlike its two
  neighbours).

### BR-SVC-011 — Statement CSV export

* **Source:** `src/LendingDesk/Forms/StatementsForm.cs:53-68` (`btnExport_Click`, wired
  at `:29`)
* **Logic:** if nothing is loaded, message box `Load a schedule first.` and return.
  Otherwise a header line
  `PERIOD_NO,DUE_DATE,PAYMENT_AMT,INTEREST_AMT,PRINCIPAL_AMT,BALANCE_AFTER` followed by
  every grid row, comma-separated, `\r\n`-terminated, written with
  `File.WriteAllText` (UTF-8 without BOM) to
  `Path.Combine(Path.GetTempPath(), "loan_" + txtLoanId.Text + "_schedule.csv")`, then
  a confirmation box `"Exported to " + path` with caption `Export complete`.
* **Quirks (must preserve or consciously change):**
  * The destination is the OS temp directory. The configured
    `StatementExportPath` (`App.config:10`, `C:\LendingDesk\Exports`) is **never read**
    by any code path (BR-DAT-010).
  * No CSV quoting or escaping: any value containing a comma or quote corrupts the row.
  * Values are written via `row.Cells[c].Value` (`.ToString()` under the hood), so dates
    and amounts are formatted in the **workstation's culture**; the export is not
    locale-stable.
  * The header is hard-coded and the columns are written by grid position, so the two
    only agree because the query's column order matches.
  * The file name embeds the raw Loan ID text; the loaded grid may correspond to a
    different ID if the box was edited after loading.

---

## 7. Duplicated logic and divergences

| # | Rule duplicated | Copy A | Copy B | Status |
|---|---|---|---|---|
| 1 | Minimum credit score by product | `LoanApplicationForm.cs:103-110` (BR-ELG-004) | `BorrowerLookupForm.cs:65-68` (BR-ELG-014) | Thresholds **match** (660/640/620); copy B **omits** the LOC 2-year rule (BR-ELG-009) and all amount/term/DTI/LTV rules, so it can pre-qualify a borrower for LOC who will then be declined. Hand-maintained duplicate flagged in code as LEND-3987. |
| 2 | Monthly payment + schedule | `Core/LoanCalculator.cs:87-134` (BR-AMT-001/002) | `database/seed/generate_schedules.sql:3-51` (BR-AMT-005) | Same algorithm, two languages. `POWER` (Oracle `NUMBER`) vs `Math.Pow` (IEEE `double`) is a latent precision divergence; verified identical on the seeded loan 1 case. Copy B additionally owns due dates (`ADD_MONTHS(FUNDED_DATE, p)`). |
| 3 | Product-type domain | `LoanApplicationForm.cs:32` / `PricingForm.cs:32` (BR-ELG-013) | `schema.sql:17` CHECK (BR-DAT-002) | `LOAN_APPLICATION.PRODUCT_TYPE` is constrained to `('TERM','LOC','EQUIP')` in the database, but `LOAN.PRODUCT_TYPE` (`schema.sql:31`) has **no CHECK** — the domain is enforced on applications and not on funded loans. *(Verified live: exactly one non-NOT-NULL check constraint exists, `SYS_C008658` on `LOAN_APPLICATION`.)* |
| 4 | Payment used for the customer's DTI vs the payment quoted on the pricing screen | `LoanApplicationForm.cs:113` — base rate (BR-ELG-005) | `PricingForm.cs:89` — priced rate (BR-PRC-008) | **Divergent by construction.** Underwriting affordability is assessed at the base rate while the borrower is quoted the priced rate; the two payments differ whenever spreads/adjustments are non-zero. |
| 5 | LTV | `LoanApplicationForm.cs:128` — computed `amount / collateral`, capped 0.90/0.85/0.80 (BR-ELG-008) | `PricingForm.cs:84` — typed by the user, banded 0.60/0.75/0.85 (BR-PRC-003) | Different provenance **and** different breakpoints; a re-keyed LTV on the pricing screen need not match the underwritten one. |
| 6 | Deposit balance / years in business / credit score | Typed into the forms (BR-PRC-004, BR-ELG-009, BR-ELG-004) | Stored on `BORROWER` (`schema.sql:8-10`) and displayed by the lookup screen | The stored values are never used for pricing or eligibility; operator-entered values win with no reconciliation. |
| 7 | Environment label | `App.config:9` `Environment=PROD` (BR-DAT-010) | `MainForm.cs:46` hard-coded `"Connected: PROD (ORCL/lending)"` | The status bar text is a literal, not read from configuration, and names an instance (`ORCL`) that does not match the configured data source (`localhost:1521/FREEPDB1`). |
| 8 | Statement export destination | `App.config:10` `StatementExportPath=C:\LendingDesk\Exports` | `StatementsForm.cs:65` `Path.GetTempPath()` | The configured path is dead configuration; exports always go to the temp directory. |

---

## 8. Quirks that MUST be preserved by the migration

These are behaviors that a "clean" reimplementation would naturally get wrong. Each is
observable, and several are locked in by the parity corpus.

1. **`double`-based exponentiation in the annuity formula** (BR-AMT-001,
   `LoanCalculator.cs:96`). Documented as deliberate ("penny-for-penny compatibility
   with historical statements", LEND-4471). Do not replace with decimal `Pow`.
2. **Away-from-zero rounding everywhere in pricing/amortization**, at 2 decimals, and
   **per-period** interest rounding that compounds into subsequent balances
   (BR-AMT-002). A closed-form or defer-rounding implementation will not match.
3. **`Math.Round(dti, 4)` / `Math.Round(ltv, 4)` on persistence use the default
   `MidpointRounding.ToEven`** (`LoanApplicationForm.cs:179-180`) — the *only*
   to-even rounding in the codebase. Stored DTI/LTV can therefore round differently from
   the away-from-zero convention used everywhere else.
4. **Comparison direction asymmetry between pricing bands**: risk-score bands are
   lower-inclusive `>=` (BR-PRC-002) while LTV bands are upper-inclusive `<=`
   (BR-PRC-003). Boundary inputs (`0.60`, `0.75`, `0.85`, `640`, `680`, `720`, `760`)
   must land exactly as the corpus records them.
5. **Eligibility boundaries are inclusive on the pass side**: `25000` and `5000000` pass
   (BR-ELG-001/002), `dti == maxDti` passes, `ltv == maxLtv` passes, `termMonths ==
   maxTerm` passes, `creditScore == minScore` passes, `yearsInBusiness == 2` passes;
   only `collateral <= 0` rejects the boundary (BR-ELG-007).
6. **Rate clamp before rounding** and the fact that the clamp is **never exercised by
   the parity corpus** (BR-PRC-005). The floor of `4.00` and ceiling of `12.50` must be
   carried over from the code, not inferred from goldens.
7. **Origination fee cap exists for TERM only** (BR-PRC-006). LOC and EQUIP fees are
   uncapped.
8. **DTI is assessed at the base rate**, not the priced rate (BR-ELG-005), and the
   approval message says so verbatim: `Est. payment at base rate:`.
9. **First-failure-only decline reasons, in a fixed rule order** (BR-ELG-010), with the
   exact `DECLINED\n<reason>` label format and colours (`Firebrick` / `DarkGreen`).
10. **Borrower ID is validated last** (BR-ELG-011) — after a full eligibility pass — so
    the observable error for a bad borrower ID is an error *after* approval, not a
    validation failure up front.
11. **Late fee grace boundary is `<= 10` days**, and `NULL` days late produces a **fee**
    while negative days produce **none**; a negative payment amount produces a **$25**
    fee (BR-SVC-001/002).
12. **Late fee screen reads the Loan Amount box as the payment amount** (BR-SVC-008,
    LEND-5102) — the displayed fee is therefore effectively always `$150`. Decide
    explicitly whether the migration preserves or fixes this; it changes a user-visible
    number.
13. **Payoff uses `MIN(BALANCE_AFTER)` and `MAX(DUE_DATE)` as independent aggregates**
    (BR-SVC-004), is driven entirely by the schedule rather than actual payments, and
    quotes `0` for a matured loan.
14. **Payoff adds back every late fee ever assessed**, unfiltered by paid status or
    as-of date (BR-SVC-007) — a permanent `+$150` on loan 2 in the seed data.
15. **Actual/365 simple-interest accrual with fractional-day sensitivity** and a
    negative-accrual floor of 0 (BR-SVC-006); the client always passes local
    `DateTime.Today` (BR-SVC-009).
16. **`NO_DATA_FOUND` asymmetry** for `GET_PAYOFF_AMOUNT`: an error when called from
    PL/SQL (the client path) but a silent `NULL` when called from SQL (BR-SVC-003).
17. **Culture-dependent parsing and formatting** throughout (`decimal.Parse`,
    `ToString("C2")`, `ToShortDateString()`, CSV cell rendering) — BR-ELG-012,
    BR-SVC-011. Behavior depends on the workstation locale.
18. **`ACTIVE_LOANS` counts loans of any status** and unescaped `LIKE` wildcards in
    borrower search (BR-ELG-015).
19. **Statement CSV goes to the temp directory with no quoting**, ignoring
    `StatementExportPath` (BR-SVC-011).
20. **Pre-qualification hint ignores the LOC 2-year rule** (BR-ELG-014, LEND-3987);
    consolidating the two copies changes what the lookup screen shows.
21. **The pricing screen enforces no eligibility rules at all** (BR-PRC-008) — it will
    happily price a $1,000 loan over 1 month at LTV 3.0.

---

## 9. Data-level rules (BR-DAT)

Source: `database/schema.sql`, cross-checked against the live data dictionary
(Appendix D). Oracle materialises every inline `NOT NULL` as a `CHECK` constraint with a
generated `SYS_C…` name; those are listed in Appendix D and summarised here by column.

### BR-DAT-001 — `BORROWER` (`schema.sql:4-12`)

| Column | Type | Rule |
|---|---|---|
| `BORROWER_ID` | `NUMBER(10)` | Primary key (live: `SYS_C008649`); no sequence — client never inserts borrowers |
| `LEGAL_NAME` | `VARCHAR2(200)` | `NOT NULL` |
| `TAX_ID` | `VARCHAR2(20)` | `NOT NULL`, **UNIQUE** (live: `SYS_C008650`) — one borrower per tax ID; no format CHECK (seed uses `84-1234567`) |
| `CREDIT_SCORE` | `NUMBER(4)` | `NOT NULL`; **no range CHECK** — 0 or 9999 are storable, and BR-PRC-002 will price them |
| `DEPOSIT_BALANCE` | `NUMBER(14,2)` | `NOT NULL`, `DEFAULT 0`; no non-negative CHECK |
| `YEARS_IN_BUSINESS` | `NUMBER(3)` | `NOT NULL`, `DEFAULT 0`; no range CHECK |
| `CREATED_AT` | `DATE` | `NOT NULL`, `DEFAULT SYSDATE` (database clock, not client clock) |

### BR-DAT-002 — `LOAN_APPLICATION.PRODUCT_TYPE` domain (`schema.sql:17`)

* **Rule:** `CHECK (PRODUCT_TYPE IN ('TERM','LOC','EQUIP'))` — live name `SYS_C008658`,
  live `SEARCH_CONDITION` verbatim: `PRODUCT_TYPE IN ('TERM','LOC','EQUIP')`, `ENABLED`.
* This is the **only** value-domain CHECK in the schema; every other live CHECK is a
  materialised `NOT NULL`. It is case-sensitive and duplicates BR-ELG-013.

### BR-DAT-003 — `LOAN_APPLICATION` structure (`schema.sql:14-25`)

| Column | Type | Rule |
|---|---|---|
| `APP_ID` | `NUMBER(10)` | Primary key (live `SYS_C008659`); populated from `SEQ_LOAN_APPLICATION.NEXTVAL` by BR-ELG-011 |
| `BORROWER_ID` | `NUMBER(10)` | `NOT NULL`, FK ⇒ `BORROWER` (BR-DAT-007) |
| `AMOUNT` | `NUMBER(14,2)` | `NOT NULL`; **the $25,000/$5,000,000 limits are not enforced here** — only in C# (BR-ELG-001/002) |
| `TERM_MONTHS` | `NUMBER(4)` | `NOT NULL`; term limits not enforced in the database |
| `CREDIT_SCORE` | `NUMBER(4)` | `NOT NULL`; score minimums not enforced in the database |
| `DTI` | `NUMBER(6,4)` | **Nullable**; max storable `99.9999`, so 4 decimals of precision are retained and a DTI ≥ 100 would raise `ORA-01438` |
| `LTV` | `NUMBER(6,4)` | **Nullable**; same precision limit |
| `STATUS` | `VARCHAR2(20)` | `NOT NULL`, `DEFAULT 'SUBMITTED'`; **no CHECK** — the seed uses `SUBMITTED`, `FUNDED`, `DECLINED`, so the status vocabulary is convention only, and the client only ever writes `'SUBMITTED'` |
| `CREATED_AT` | `DATE` | `NOT NULL`, `DEFAULT SYSDATE`; BR-ELG-011 passes `SYSDATE` explicitly, so the value is always the database clock |

* **Note:** declined applications are **not** persisted — `Reject(...)` returns before
  `SaveApplication`. The `DECLINED` status in the seed data has no in-application
  writer.

### BR-DAT-004 — `LOAN` structure (`schema.sql:27-38`)

| Column | Type | Rule |
|---|---|---|
| `LOAN_ID` | `NUMBER(10)` | Primary key (live `SYS_C008669`) |
| `APP_ID` | `NUMBER(10)` | **Nullable** FK ⇒ `LOAN_APPLICATION` — a loan may exist with no application |
| `BORROWER_ID` | `NUMBER(10)` | `NOT NULL` FK ⇒ `BORROWER` (denormalised alongside `APP_ID`; the two can disagree — nothing enforces `LOAN.BORROWER_ID = LOAN_APPLICATION.BORROWER_ID`) |
| `PRODUCT_TYPE` | `VARCHAR2(10)` | `NOT NULL`, **no domain CHECK** (divergence #3 in §7) |
| `PRINCIPAL` | `NUMBER(14,2)` | `NOT NULL` |
| `ANNUAL_RATE` | `NUMBER(6,3)` | `NOT NULL` — **3 decimals**, while pricing produces 2 (BR-PRC-005); the rate floor/ceiling is not enforced here |
| `TERM_MONTHS` | `NUMBER(4)` | `NOT NULL` |
| `ORIG_FEE` | `NUMBER(12,2)` | `NOT NULL`; fee floors/cap not enforced here |
| `FUNDED_DATE` | `DATE` | `NOT NULL`; drives due dates (BR-AMT-005) and the payoff fallback (BR-SVC-005) |
| `STATUS` | `VARCHAR2(20)` | `NOT NULL`, `DEFAULT 'ACTIVE'`, no CHECK; **no rule anywhere reads it** (see BR-ELG-015 `ACTIVE_LOANS`) |

* There is **no writer for `LOAN` in the application** — funding happens outside this
  system (or by hand). The migration must source this process elsewhere.

### BR-DAT-005 — `PAYMENT_SCHEDULE` (`schema.sql:40-49`)

* Composite primary key `CONSTRAINT PK_PAYMENT_SCHEDULE PRIMARY KEY (LOAN_ID, PERIOD_NO)`
  — the only explicitly **named** constraint in the schema (live: present, `ENABLED`,
  with its supporting index of the same name). One row per loan per period.
* All seven columns are `NOT NULL`; `PAYMENT_AMT`/`INTEREST_AMT`/`PRINCIPAL_AMT` are
  `NUMBER(12,2)` and `BALANCE_AFTER` is `NUMBER(14,2)`.
* No CHECK ties `PAYMENT_AMT` to `INTEREST_AMT + PRINCIPAL_AMT`, and nothing enforces a
  monotonically decreasing `BALANCE_AFTER` — the invariant BR-SVC-004 silently depends
  on.
* Rows are written only by BR-AMT-005 (setup/seed), never by the client.

### BR-DAT-006 — `PAYMENT` (`schema.sql:51-59`)

* `PAYMENT_ID NUMBER(10)` primary key (live `SYS_C008687`); `LOAN_ID` `NOT NULL` FK ⇒
  `LOAN`; `PERIOD_NO NUMBER(4) NOT NULL`; `PAID_DATE DATE NOT NULL`;
  `AMOUNT NUMBER(12,2) NOT NULL`; `DAYS_LATE NUMBER(4) NOT NULL DEFAULT 0`;
  `LATE_FEE NUMBER(10,2) NOT NULL DEFAULT 0`.
* **Rules by omission:** `(LOAN_ID, PERIOD_NO)` is **not** unique and **not** an FK to
  `PAYMENT_SCHEDULE`, so duplicate or orphan period payments are storable;
  `DAYS_LATE`/`LATE_FEE` are stored values that nothing reconciles against
  BR-SVC-001/002 (they can be inconsistent with the package's own policy); there is no
  paid/unpaid flag on `LATE_FEE`, which is the root of the BR-SVC-007 quirk.
* No writer exists in the application — payments are recorded by another system.

### BR-DAT-007 — Referential integrity

*(Verified live: 5 foreign keys, all `ENABLED`, all with `DELETE_RULE = NO ACTION` —
i.e. no `ON DELETE CASCADE` and no `ON DELETE SET NULL` anywhere.)*

| Child | Column | Parent |
|---|---|---|
| `LOAN_APPLICATION` | `BORROWER_ID` | `BORROWER` |
| `LOAN` | `APP_ID` | `LOAN_APPLICATION` |
| `LOAN` | `BORROWER_ID` | `BORROWER` |
| `PAYMENT_SCHEDULE` | `LOAN_ID` | `LOAN` |
| `PAYMENT` | `LOAN_ID` | `LOAN` |

Consequence: a borrower or loan with history cannot be deleted; the FK violation on an
unknown Borrower ID is the mechanism behind the BR-ELG-011 quirk.

### BR-DAT-008 — Sequences (`schema.sql:61-63`)

| Sequence | Start | Used by |
|---|---|---|
| `SEQ_LOAN_APPLICATION` | `1000` | `LoanApplicationForm.SaveApplication` (BR-ELG-011) |
| `SEQ_LOAN` | `5000` | **nothing in the codebase** |
| `SEQ_PAYMENT` | `90000` | **nothing in the codebase** |

Default cache/increment (no `NOCACHE`, `INCREMENT BY 1`), so gaps are expected and
`APP_ID` is not gap-free. The seed inserts `APP_ID` 1-7, `LOAN_ID` 1-5 and
`PAYMENT_ID` 90001-90005 **literally**, below/around the sequence start values — the
`SEQ_PAYMENT` start of `90000` is already behind the seeded payment IDs, so the first
sequence-generated payment ID would collide with `90001`. No code path exercises this
today.

### BR-DAT-009 — Indexes (`schema.sql:65-67`)

`IX_APP_BORROWER ON LOAN_APPLICATION(BORROWER_ID)`,
`IX_LOAN_BORROWER ON LOAN(BORROWER_ID)`, `IX_PAYMENT_LOAN ON PAYMENT(LOAN_ID)`.
Access paths only — no uniqueness semantics. Notably there is **no** index supporting
the borrower search (BR-ELG-015), which does `UPPER(LEGAL_NAME) LIKE '%…%'`, nor on
`PAYMENT_SCHEDULE.DUE_DATE` used by BR-SVC-004.

### BR-DAT-010 — Configuration (`src/LendingDesk/App.config`)

| Key | Value (verbatim) | Consumed by |
|---|---|---|
| connection string `LendingDb` | `User Id=lending;Password=lending_pw_2014;Data Source=localhost:1521/FREEPDB1`, provider `Oracle.ManagedDataAccess.Client` | `OracleDb.ConnectionString` (`:10-18`); missing ⇒ `InvalidOperationException("LendingDb connection string missing from app.config")` |
| `Environment` | `PROD` | **nothing** — the status bar text is a literal (§7 #7) |
| `StatementExportPath` | `C:\LendingDesk\Exports` | **nothing** — exports go to the temp path (§7 #8) |

* **Finding:** *no business threshold is externalised.* Every limit, band, floor, cap
  and rate in this system is a compiled-in constant (C#) or a PL/SQL literal. There is
  nothing to migrate as configuration and nothing an operator can retune without a
  release — and correspondingly, no environment-specific threshold divergence to worry
  about.
* Credentials are stored in cleartext in `App.config`, and the same credentials appear
  in `docker-compose.yml` and `database/setup-db.sh`. Called out for the migration's
  secrets story; not a business rule.

---

## Appendix A — Complete UI event handler inventory

All 12 `+=` event wireups in `src/LendingDesk/Forms/*.cs` (`grep -n '+='` returns 14
lines; the two excluded are the `y += …` layout statements at
`LoanApplicationForm.cs:64` and `PricingForm.cs:73`):

| # | Wireup | Handler | Rules |
|---|---|---|---|
| 1 | `MainForm.cs:33` `btnNewApp.Click` | inline lambda ⇒ `new LoanApplicationForm().ShowDialog(this)` | navigation only |
| 2 | `MainForm.cs:36` `btnPricing.Click` | inline lambda ⇒ `new PricingForm().ShowDialog(this)` | navigation only |
| 3 | `MainForm.cs:39` `btnLookup.Click` | inline lambda ⇒ `new BorrowerLookupForm().ShowDialog(this)` | navigation only |
| 4 | `MainForm.cs:42` `btnStatements.Click` | inline lambda ⇒ `new StatementsForm().ShowDialog(this)` | navigation only |
| 5 | `LoanApplicationForm.cs:46` `btnSubmit.Click` | `btnSubmit_Click` (`:69-159`) | BR-ELG-001…012 |
| 6 | `PricingForm.cs:42` `btnPrice.Click` | `btnPrice_Click` (`:76-102`) | BR-PRC-008 ⇒ BR-PRC-005/006, BR-AMT-001/002 |
| 7 | `PricingForm.cs:54` `btnLate.Click` | `btnLateFee_Click` (`:104-118`) | BR-SVC-008 ⇒ BR-SVC-001/002 |
| 8 | `BorrowerLookupForm.cs:25` `btnSearch.Click` | `btnSearch_Click` (`:41-52`) | BR-ELG-015 |
| 9 | `BorrowerLookupForm.cs:32` `grid.SelectionChanged` | `grid_SelectionChanged` (`:54-76`) | BR-ELG-014 |
| 10 | `StatementsForm.cs:27` `btnLoad.Click` | `btnLoad_Click` (`:45-51`) | BR-SVC-010 |
| 11 | `StatementsForm.cs:29` `btnExport.Click` | `btnExport_Click` (`:53-68`) | BR-SVC-011 |
| 12 | `StatementsForm.cs:31` `btnPayoff.Click` | `btnPayoff_Click` (`:70-82`) | BR-SVC-009 ⇒ BR-SVC-003…007 |

Totals by file: `MainForm` 4 (all inline lambdas), `LoanApplicationForm` 1,
`PricingForm` 2, `BorrowerLookupForm` 2, `StatementsForm` 3 — 12 wireups, of which 8
carry business rules.

Non-handler UI behavior with rule content: `MainForm.cs:11` window title
`Contoso Commercial Lending Desk v3.8.2`; `MainForm.cs:26` support text
`Internal use only.  Direct issues to the Lending Systems team (x4471).` (two spaces
after the period); `MainForm.cs:46` status bar
`"Connected: PROD (ORCL/lending)   |   User: " + Environment.UserName.ToUpperInvariant()`;
`LoanApplicationForm.cs:51` initial result text
`Enter application details and press Submit.`; `Program.cs:9-15` single-threaded
apartment entry point running `MainForm` (no login, no authorisation rule anywhere in
the application).

## Appendix B — Complete method inventory (`Core/`, `Data/`)

`src/LendingDesk/Core/LoanCalculator.cs` (static class):

| Member | Lines | Rule |
|---|---|---|
| `RateFloor = 4.00m` | 13 | BR-PRC-005 |
| `RateCeiling = 12.50m` | 14 | BR-PRC-005 |
| `GetBaseRate(string)` | 17-26 | BR-PRC-001, BR-PRC-007 |
| `GetRiskSpread(int)` | 28-35 | BR-PRC-002 |
| `GetLtvAdjustment(decimal)` | 37-43 | BR-PRC-003 |
| `GetRelationshipDiscount(decimal)` | 45-50 | BR-PRC-004 |
| `PriceRate(string,int,decimal,decimal)` | 52-61 | BR-PRC-005 |
| `CalcOriginationFee(decimal,string)` | 63-85 | BR-PRC-006, BR-PRC-007 |
| `MonthlyPayment(decimal,decimal,int)` | 87-99 | BR-AMT-001, BR-AMT-003 |
| `BuildSchedule(decimal,decimal,int)` | 101-134 | BR-AMT-002, BR-AMT-004 |
| `AmortizationRow` (`Period`, `Payment`, `Interest`, `Principal`, `Balance`) | 137-144 | output contract of BR-AMT-002 |

`src/LendingDesk/Data/OracleDb.cs` (static class — no ORM, raw ADO.NET):

| Member | Lines | Behavior |
|---|---|---|
| `ConnectionString` | 10-18 | reads `ConnectionStrings["LendingDb"]`; throws `InvalidOperationException("LendingDb connection string missing from app.config")` when absent (BR-DAT-010) |
| `Open()` | 20-25 | new `OracleConnection` per call, opened immediately; no pooling configuration, no retry |
| `Query(string, params OracleParameter[])` | 27-41 | `BindByName = true`, fills a `DataTable` via `OracleDataAdapter`; connection disposed per call |
| `Execute(string, params OracleParameter[])` | 43-52 | `ExecuteNonQuery`; **no explicit transaction** — each statement stands alone |
| `CalcLateFee(decimal,int)` | 55-68 | `CommandType.StoredProcedure` call to `PKG_LENDING.CALC_LATE_FEE` with a `ReturnValue` parameter; result converted via `Convert.ToDecimal(ret.Value.ToString())` — a `ToString()` round-trip, so a `NULL` return (BR-SVC-001 quirk) throws inside `Convert` |
| `GetPayoffAmount(int,DateTime)` | 71-84 | same pattern for `PKG_LENDING.GET_PAYOFF_AMOUNT`; `p_as_of` bound as `OracleDbType.Date` |

## Appendix C — Complete embedded-SQL inventory

| # | Location | Statement | Rule |
|---|---|---|---|
| 1 | `LoanApplicationForm.cs:169-180` | `INSERT INTO LOAN_APPLICATION (…) VALUES (SEQ_LOAN_APPLICATION.NEXTVAL, :bid, :prod, :amt, :term, :score, :dti, :ltv, 'SUBMITTED', SYSDATE)` | BR-ELG-011 |
| 2 | `BorrowerLookupForm.cs:44-51` | `SELECT B.BORROWER_ID, B.LEGAL_NAME, B.TAX_ID, B.CREDIT_SCORE, B.DEPOSIT_BALANCE, B.YEARS_IN_BUSINESS, (SELECT COUNT(*) FROM LOAN L WHERE L.BORROWER_ID = B.BORROWER_ID) AS ACTIVE_LOANS FROM BORROWER B WHERE UPPER(B.LEGAL_NAME) LIKE :term OR B.TAX_ID LIKE :term ORDER BY B.LEGAL_NAME` | BR-ELG-015 |
| 3 | `StatementsForm.cs:47-50` | `SELECT PERIOD_NO, DUE_DATE, PAYMENT_AMT, INTEREST_AMT, PRINCIPAL_AMT, BALANCE_AFTER FROM PAYMENT_SCHEDULE WHERE LOAN_ID = :id ORDER BY PERIOD_NO` | BR-SVC-010 |
| 4 | `OracleDb.cs:58` | `PKG_LENDING.CALC_LATE_FEE` (stored function call) | BR-SVC-001/002 |
| 5 | `OracleDb.cs:74` | `PKG_LENDING.GET_PAYOFF_AMOUNT` (stored function call) | BR-SVC-003…007 |

All five are fully parameterised (`BindByName = true`); there is no string-concatenated
SQL and therefore no injection surface. Statements 1-3 are the complete set of SQL text
in the C# codebase — no other file contains SQL.

## Appendix D — Live database cross-check

Environment: `gvenzl/oracle-free:23-slim` (`docker-compose.yml`) initialised with
`./database/setup-db.sh`; schema `LENDING` on `localhost:1521/FREEPDB1`. Solution builds
clean (`dotnet build Contoso.Lending.Desktop.sln` — 0 warnings, 0 errors).

**Objects (all `VALID`):** tables `BORROWER`, `LOAN`, `LOAN_APPLICATION`, `PAYMENT`,
`PAYMENT_SCHEDULE`; sequences `SEQ_LOAN`, `SEQ_LOAN_APPLICATION`, `SEQ_PAYMENT`;
indexes `IX_APP_BORROWER`, `IX_LOAN_BORROWER`, `IX_PAYMENT_LOAN`, `PK_PAYMENT_SCHEDULE`
plus the constraint-support indexes `SYS_C008649/008650/008659/008669/008687`;
`PKG_LENDING` (`PACKAGE` and `PACKAGE BODY`).

**Triggers: none.** `USER_TRIGGERS` is empty — there is no trigger-resident business
logic in this system, so nothing hidden behind DML.

**Constraints:** 35 `CHECK`, 5 `PRIMARY KEY`, 5 `FOREIGN KEY`, 1 `UNIQUE`, all
`ENABLED`. 34 of the 35 checks are Oracle-materialised `NOT NULL` declarations; the only
value-domain check is `SYS_C008658` on `LOAN_APPLICATION`:
`PRODUCT_TYPE IN ('TERM','LOC','EQUIP')` (BR-DAT-002). Full list by table:

* `BORROWER` — `SYS_C008643` `"LEGAL_NAME" IS NOT NULL`, `SYS_C008644` `"TAX_ID" IS NOT NULL`,
  `SYS_C008645` `"CREDIT_SCORE" IS NOT NULL`, `SYS_C008646` `"DEPOSIT_BALANCE" IS NOT NULL`,
  `SYS_C008647` `"YEARS_IN_BUSINESS" IS NOT NULL`, `SYS_C008648` `"CREATED_AT" IS NOT NULL`,
  `SYS_C008649` PK, `SYS_C008650` UNIQUE (`TAX_ID`).
* `LOAN_APPLICATION` — `SYS_C008651`…`SYS_C008657` (`BORROWER_ID`, `PRODUCT_TYPE`,
  `AMOUNT`, `TERM_MONTHS`, `CREDIT_SCORE`, `STATUS`, `CREATED_AT` `IS NOT NULL`),
  `SYS_C008658` product-domain CHECK, `SYS_C008659` PK, `SYS_C008660` FK ⇒ `BORROWER`.
  `DTI` and `LTV` are the only nullable columns.
* `LOAN` — `SYS_C008661`…`SYS_C008668` (`BORROWER_ID`, `PRODUCT_TYPE`, `PRINCIPAL`,
  `ANNUAL_RATE`, `TERM_MONTHS`, `ORIG_FEE`, `FUNDED_DATE`, `STATUS` `IS NOT NULL`),
  `SYS_C008669` PK, `SYS_C008670` FK ⇒ `LOAN_APPLICATION`, `SYS_C008671` FK ⇒
  `BORROWER`. `APP_ID` is nullable. **No product-domain CHECK** (§7 #3).
* `PAYMENT_SCHEDULE` — `SYS_C008672`…`SYS_C008678` (all seven columns `IS NOT NULL`),
  `PK_PAYMENT_SCHEDULE` PK `(LOAN_ID, PERIOD_NO)`, `SYS_C008680` FK ⇒ `LOAN`.
* `PAYMENT` — `SYS_C008681`…`SYS_C008686` (`LOAN_ID`, `PERIOD_NO`, `PAID_DATE`,
  `AMOUNT`, `DAYS_LATE`, `LATE_FEE` `IS NOT NULL`), `SYS_C008687` PK, `SYS_C008688`
  FK ⇒ `LOAN`.

**Defaults (`USER_TAB_COLUMNS.DATA_DEFAULT`):** `BORROWER.DEPOSIT_BALANCE = 0`,
`BORROWER.YEARS_IN_BUSINESS = 0`, `BORROWER.CREATED_AT = SYSDATE`,
`LOAN_APPLICATION.STATUS = 'SUBMITTED'`, `LOAN_APPLICATION.CREATED_AT = SYSDATE`,
`LOAN.STATUS = 'ACTIVE'`, `PAYMENT.DAYS_LATE = 0`, `PAYMENT.LATE_FEE = 0`. No other
column has a default.

**`ALL_SOURCE`/`USER_SOURCE` cross-check:** the only PL/SQL source in the schema is
`PKG_LENDING` (spec + body), byte-for-byte the two functions documented in BR-SVC-001…
007. The `generate_schedules.sql` logic (BR-AMT-005) is an **anonymous block executed at
setup time**, so it is *not* stored in the data dictionary — it exists only in the repo,
and its output (the `PAYMENT_SCHEDULE` rows) is all the database retains of it. Anyone
auditing only the data dictionary would miss this rule entirely.

**Drift:** no schema drift. Every table, sequence, declared index, constraint and
package in the checked-in DDL is present in the live database, and the live database
contains no object or constraint that the DDL does not account for (the `SYS_C…` names
are Oracle-generated names for the DDL's unnamed inline constraints, and the
`SYS_C…`/`PK_PAYMENT_SCHEDULE` indexes are their supporting indexes).

## Appendix E — Parity corpus mapping

`tools/ParityCorpusGenerator/Program.cs` executes the legacy logic and writes
`parity/golden/*.json` as `{ruleIds, input, expected}` records — the behavioral contract
for the migrated service layer. `ruleIds` is an array of the canonical IDs of this
catalog: the rule(s) the file's matrix targets plus, for intake cases, the rule that
actually decided that case. File names carry the canonical rules the matrix is built to
pin (contiguous runs as `first-last`, non-contiguous joined with `+`).

| Canonical rules | File | Records | Input matrix |
|---|---|---|---|
| BR-PRC-001 | `BR-PRC-001_base_rate.json` | 3 | each product |
| BR-PRC-002 | `BR-PRC-002_risk_spread.json` | 15 | scores 300, 550, 639-641, 679-681, 719-721, 759-761, 850 |
| BR-PRC-003 | `BR-PRC-003_ltv_adjustment.json` | 12 | LTV 0.10, 0.59-0.61, 0.74-0.76, 0.84-0.86, 0.95, 1.00 |
| BR-PRC-004 | `BR-PRC-004_relationship_discount.json` | 8 | 0, 50k, 99999.99, 100k, 100000.01, 249999.99, 250k, 1M |
| BR-PRC-005 | `BR-PRC-005_priced_rate.json` | 180 | 3 products × scores {600,640,680,720,760} × LTV {0.50,0.70,0.80,0.90} × deposits {0,150k,300k} |
| BR-PRC-006 | `BR-PRC-006_origination_fee.json` | 30 | 3 products × amounts {25k, 46666, 46667, 50k, 100k, 466666, 2499999, 2.5M, 2500001, 5M} |
| BR-AMT-001 | `BR-AMT-001_monthly_payment.json` | 125 | principals {25k, 100k, 450k, 1234567.89, 5M} × rates {0, 4.00, 6.50, 7.77, 12.50} × terms {12,36,60,84,120} |
| BR-AMT-002, BR-AMT-004 | `BR-AMT-002+004_amortization_schedule.json` | 5 schedules | (100k, 6.50, 60), (450k, 7.25, 84), (25k, 12.50, 12), (820k, 6.35, 120), (50k, 0, 36) — every schedule runs to its final period, so each record also pins BR-AMT-004 |
| BR-ELG-001, BR-ELG-002 (+ BR-ELG-011 on the 15 approvals) | `BR-ELG-001-002_amount_limits.json` | 36 | 3 products × amounts {0, -1, 1, 24999.99, 25000, 25000.01, 1M, 4999999.99, 5M, 5000000.01, 5000001, 9999999} |
| BR-ELG-003 (+ BR-ELG-011) | `BR-ELG-003_term_limits.json` | 30 | 3 products × {0, 1, 11, 12, 13, 24, max-1, max, max+1, 999} |
| BR-ELG-004 (+ BR-ELG-011) | `BR-ELG-004_minimum_credit_score.json` | 42 | 3 products × scores {0, 300, 619, 620, 621, 639, 640, 641, 659, 660, 661, 719, 720, 850} |
| BR-ELG-005, BR-ELG-006 (+ BR-ELG-011) | `BR-ELG-005-006_dti_cap.json` | 30 | 3 products × 10 monthly-debt values at and ±0.01/±1 around the debt that puts DTI exactly on the 0.40/0.45 cap, plus 0 and 5000 |
| BR-ELG-007 (+ BR-ELG-008 on 6 cases) | `BR-ELG-007_collateral_required.json` | 15 | 3 products × collateral {0, -0.01, -100000, 0.01, 1} — the two positive-but-tiny values get past this rule and decline on LTV instead (BR-ELG-008) |
| BR-ELG-008 (+ BR-ELG-011) | `BR-ELG-008_ltv_cap.json` | 24 | 3 products × 8 collateral values around the $100,000 that puts LTV exactly on the 0.80/0.85/0.90 cap |
| BR-ELG-009 (+ BR-ELG-011) | `BR-ELG-009_years_in_business.json` | 18 | 3 products × years {-1, 0, 1, 2, 3, 40} — only LOC declines |
| BR-ELG-010 (+ the rule each case stops at) | `BR-ELG-010_rule_precedence.json` | 8 | applications breaking several rules at once; the first-failure message is the expected value |
| BR-ELG-011 | `BR-ELG-011_approval_result.json` | 12 | 3 products × 4 amount/collateral/income/debt combinations built to approve; the first LOC case declines on DTI (0.410 vs. the 0.40 LOC cap) instead and cites BR-ELG-006 |
| BR-ELG-012 | `BR-ELG-012_numeric_validation.json` | 10 | one unparseable field at a time, plus a bad borrower id on an otherwise approvable application |
| BR-ELG-014 | `BR-ELG-014_prequal_hint.json` | 11 | fixture borrowers on each of 619/620/621, 639/640/641, 659/660/661, 300, 850 |
| BR-ELG-014 + the intake rule that declines the same borrower | `BR-ELG-014_prequal_hint_divergence.json` | 9 | both screens' answers for the same borrower + `ScreensAgree`; the disagreements are the contract |
| BR-SVC-001 (all 150), BR-SVC-002 (the 75 past grace) | `BR-SVC-001-002_late_fee.json` | 150 | 15 payment amounts × 10 `days_late` values incl. 10 / 10.5 / 11 and negatives |
| BR-SVC-003…007 (BR-SVC-005 on the 20 pre-first-payment cases) | `BR-SVC-003-007_payoff_quote_scheduled.json` | 55 | seeded loans 1-5 × as-of dates derived from their pinned funded/due dates |
| BR-SVC-003…007 (BR-SVC-005 on all 12) | `BR-SVC-003-007_payoff_quote_no_schedule.json` | 12 | fixture loans with no `PAYMENT_SCHEDULE` rows, incl. a 0% loan and an as-of date before funding |

29 of the 49 canonical rules are covered here (840 records in 23 files). The other 20 —
`BR-ELG-013`, `BR-ELG-015`, `BR-PRC-007`, `BR-PRC-008`, `BR-AMT-003`, `BR-AMT-005`,
`BR-SVC-008`…`011` and all ten `BR-DAT-*` — are verified at another parity level;
`docs/parity-reconciliation.md` states the level and the reason per rule.

**Residual gap inside the covered rules:** the `BR-PRC-005` matrix never reaches the
`4.00` floor or the `12.50` ceiling (observed range 6.10-10.90), so the clamp must be
carried over from the code, not inferred from goldens.
