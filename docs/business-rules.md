# Business-Rule Catalog — Contoso Commercial Lending Desk (legacy)

Authoritative, deterministic catalog of **every** business rule implemented in this
repository (WinForms code-behind, `Core/`, `Data/`, embedded SQL, `App.config`, the
Oracle schema and `PKG_LENDING`). It exists so the rules can be re-implemented **1:1**
in the modern service layer.

- Scope of the sweep and the verification evidence: [`business-rules-sources.md`](business-rules-sources.md).
- Nothing in this document proposes a change. Legacy quirks and bugs are **documented and
  preserved**, never corrected (see [Preserved legacy bugs](#12-preserved-legacy-bugs)).
- Line references are `file:line` against the commit that introduced this document.

## 1. Reading conventions

| Convention | Meaning |
|---|---|
| `>= x` / `<= x` | inclusive boundary — the stated value itself satisfies the comparison |
| `> x` / `< x` | strict boundary — the stated value itself does **not** satisfy the comparison |
| "reject at" | the condition that produces a decline; the complement is the pass band |
| `AwayFromZero` | `Math.Round(v, n, MidpointRounding.AwayFromZero)` — 0.005 → 0.01 |
| `ToEven` | `Math.Round(v, n)` with the .NET default (banker's rounding) — 0.00005 → 0.0000 |
| Oracle `ROUND` | half-away-from-zero on `NUMBER` (verified: `ROUND(2.005,2)=2.01`, `ROUND(-2.005,2)=-2.01`) |
| `C2` | .NET currency format under **CurrentCulture**; on the production en-US desktops `1234.5 → $1,234.50`, `-25 → -$25.00`, `0 → $0.00` |
| `decimal` | .NET `System.Decimal` (base-10, 28–29 significant digits) |
| `double` | IEEE-754 binary64 — used **only** in the `Math.Pow` round-trip of BR-AMT-001 |

All monetary and rate thresholds are **hard-coded in C# or PL/SQL**. None are
configurable (see [BR-CFG-001..003](#9-configuration-br-cfg)).

## 2. Summary table of all rule IDs

| Rule ID | Name | Primary source |
|---|---|---|
| [BR-ELG-001](#br-elg-001) | Loan amount minimum ($25,000) | `Forms/LoanApplicationForm.cs:83` |
| [BR-ELG-002](#br-elg-002) | Loan amount desk maximum ($5,000,000) | `Forms/LoanApplicationForm.cs:88` |
| [BR-ELG-003](#br-elg-003) | Term limits by product (12 .. 120/84/36) | `Forms/LoanApplicationForm.cs:95` |
| [BR-ELG-004](#br-elg-004) | Minimum credit score by product (640/660/620) | `Forms/LoanApplicationForm.cs:103` |
| [BR-ELG-005](#br-elg-005) | DTI cap (LOC 0.40, others 0.45; est. payment at base rate) | `Forms/LoanApplicationForm.cs:113` |
| [BR-ELG-006](#br-elg-006) | Collateral value required (`> 0`) | `Forms/LoanApplicationForm.cs:123` |
| [BR-ELG-007](#br-elg-007) | LTV cap by product (0.90/0.85/0.80) | `Forms/LoanApplicationForm.cs:128` |
| [BR-ELG-008](#br-elg-008) | LOC minimum 2 years in business | `Forms/LoanApplicationForm.cs:137` |
| [BR-ELG-009](#br-elg-009) | Overall eligibility decision, result strings, evaluation order | `Forms/LoanApplicationForm.cs:69` |
| [BR-ELG-010](#br-elg-010) | Approved-application persistence (sequence, status, 4-dp DTI/LTV) | `Forms/LoanApplicationForm.cs:167` |
| [BR-ELG-011](#br-elg-011) | Application input parsing & error handling | `Forms/LoanApplicationForm.cs:71` |
| [BR-PQL-001](#br-pql-001) | Borrower-lookup pre-qualification hint bands (LEND-3987) | `Forms/BorrowerLookupForm.cs:65` |
| [BR-PQL-002](#br-pql-002) | Borrower search semantics + "ACTIVE_LOANS" count | `Forms/BorrowerLookupForm.cs:43` |
| [BR-PRC-001](#br-prc-001) | Base rate by product | `Core/LoanCalculator.cs:17` |
| [BR-PRC-002](#br-prc-002) | Risk spread by credit score | `Core/LoanCalculator.cs:28` |
| [BR-PRC-003](#br-prc-003) | LTV pricing adjustment | `Core/LoanCalculator.cs:37` |
| [BR-PRC-004](#br-prc-004) | Relationship (deposit) discount | `Core/LoanCalculator.cs:45` |
| [BR-PRC-005](#br-prc-005) | Priced rate = sum, floor 4.00, ceiling 12.50, round 2 AwayFromZero | `Core/LoanCalculator.cs:52` |
| [BR-PRC-006](#br-prc-006) | Origination fee by product (rate, minimum, TERM cap 25,000) | `Core/LoanCalculator.cs:63` |
| [BR-PRC-007](#br-prc-007) | Unknown product type rejection (`ArgumentException`) | `Core/LoanCalculator.cs:24`, `:82` |
| [BR-AMT-001](#br-amt-001) | Monthly payment (annuity, `double` `Math.Pow`, zero-rate branch) | `Core/LoanCalculator.cs:87` |
| [BR-AMT-002](#br-amt-002) | Amortization schedule (per-period rounding, drift absorption, early exit) | `Core/LoanCalculator.cs:101` |
| [BR-AMT-003](#br-amt-003) | Non-positive term rejection | `Core/LoanCalculator.cs:89` |
| [BR-SVC-001](#br-svc-001) | Late fee (10-day grace, 5%, min $25, cap $150) | `database/plsql/pkg_lending.sql:20` |
| [BR-SVC-002](#br-svc-002) | Payoff quote (balance + accrued actual/365 + all late fees) | `database/plsql/pkg_lending.sql:43` |
| [BR-SVC-003](#br-svc-003) | Stored-function invocation & return marshalling | `Data/OracleDb.cs:54`, `:70` |
| [BR-SVC-004](#br-svc-004) | Payoff as-of date = client `DateTime.Today` | `Forms/StatementsForm.cs:74` |
| [BR-UI-001](#br-ui-001) | Pricing screen output strings/formats | `Forms/PricingForm.cs:91` |
| [BR-UI-002](#br-ui-002) | Pricing screen schedule grid binding/columns | `Forms/PricingForm.cs:95` |
| [BR-UI-003](#br-ui-003) | Pricing screen validation message box | `Forms/PricingForm.cs:97` |
| [BR-UI-004](#br-ui-004) | Late-fee display and error box | `Forms/PricingForm.cs:111` |
| [BR-UI-005](#br-ui-005) | Late fee reuses the Loan Amount box (LEND-5102) | `Forms/PricingForm.cs:108` |
| [BR-UI-006](#br-ui-006) | Application result panel strings and colors | `Forms/LoanApplicationForm.cs:144` |
| [BR-UI-007](#br-ui-007) | Application error message boxes | `Forms/LoanApplicationForm.cs:149` |
| [BR-UI-008](#br-ui-008) | Pre-qualification label text and silent blanking | `Forms/BorrowerLookupForm.cs:70` |
| [BR-UI-009](#br-ui-009) | Statements schedule load (query, columns, order) | `Forms/StatementsForm.cs:45` |
| [BR-UI-010](#br-ui-010) | CSV export format and destination path | `Forms/StatementsForm.cs:53` |
| [BR-UI-011](#br-ui-011) | Payoff label format | `Forms/StatementsForm.cs:75` |
| [BR-UI-012](#br-ui-012) | Product list and default selection | `Forms/LoanApplicationForm.cs:32`, `Forms/PricingForm.cs:32` |
| [BR-UI-013](#br-ui-013) | Launcher navigation, title and status bar text | `Forms/MainForm.cs:11` |
| [BR-UI-014](#br-ui-014) | Blank deposit balance treated as 0 | `Forms/PricingForm.cs:85` |
| [BR-UI-015](#br-ui-015) | Culture-dependent parsing and formatting | `Forms/*.cs` (all `Parse`/`ToString`) |
| [BR-CFG-001](#br-cfg-001) | Database target / credentials from `App.config` | `src/LendingDesk/App.config:5` |
| [BR-CFG-002](#br-cfg-002) | `Environment=PROD` app setting (never read) | `src/LendingDesk/App.config:9` |
| [BR-CFG-003](#br-cfg-003) | `StatementExportPath` app setting (never read) | `src/LendingDesk/App.config:10` |
| [BR-DAT-001](#br-dat-001) | `BORROWER` declarative rules | `database/schema.sql:4` |
| [BR-DAT-002](#br-dat-002) | `LOAN_APPLICATION` declarative rules (incl. product CHECK) | `database/schema.sql:14` |
| [BR-DAT-003](#br-dat-003) | `LOAN` declarative rules | `database/schema.sql:27` |
| [BR-DAT-004](#br-dat-004) | `PAYMENT_SCHEDULE` declarative rules | `database/schema.sql:40` |
| [BR-DAT-005](#br-dat-005) | `PAYMENT` declarative rules | `database/schema.sql:51` |
| [BR-DAT-006](#br-dat-006) | Sequences and start values | `database/schema.sql:61` |
| [BR-DAT-007](#br-dat-007) | Indexes | `database/schema.sql:65` |
| [BR-DAT-008](#br-dat-008) | No triggers; `PKG_LENDING` is the only stored code | live data dictionary |
| [BR-DAT-009](#br-dat-009) | No database enforcement of any eligibility/pricing threshold | live data dictionary |
| [BR-DAT-010](#br-dat-010) | Seed schedule generator duplicates BR-AMT-001/002 in PL/SQL | `database/seed/generate_schedules.sql:19` |

55 rules. Families: ELG 11, PQL 2, PRC 7, AMT 3, SVC 4, UI 15, CFG 3, DAT 10.

---

## 3. Eligibility (BR-ELG)

All eligibility logic lives in one handler: `LoanApplicationForm.btnSubmit_Click`
(`src/LendingDesk/Forms/LoanApplicationForm.cs:69-159`), wired at
`src/LendingDesk/Forms/LoanApplicationForm.cs:46`. The handler is **short-circuiting**:
the first failing rule sets the decline text and `return`s, so exactly one decline reason
is ever shown. See [§13 evaluation order](#13-eligibility-rule-evaluation-order).

<a name="br-elg-001"></a>
### BR-ELG-001 — Loan amount minimum

- **Statement**: An application for less than $25,000 is declined.
- **Source**: `src/LendingDesk/Forms/LoanApplicationForm.cs:83-87`
- **Inputs**: `amount` (decimal, "Loan Amount ($)" text box).
- **Boundary**: reject when `amount < 25000m` (strict). `amount == 25000.00` passes.
  No product variation. Negative and zero amounts fall in this decline.
- **Rounding/precision**: none; `decimal` compared exactly as parsed.
- **User-visible output**: result panel = `"DECLINED\nLoan amount below $25,000 minimum."`,
  fore colour `Color.Firebrick` (BR-UI-006).
- **Order**: rule 1 — wins over every other decline.

<a name="br-elg-002"></a>
### BR-ELG-002 — Loan amount desk maximum

- **Statement**: An application above $5,000,000 is declined and referred to Credit Committee.
- **Source**: `src/LendingDesk/Forms/LoanApplicationForm.cs:88-92`
- **Inputs**: `amount`.
- **Boundary**: reject when `amount > 5000000m` (strict). `amount == 5000000.00` passes.
- **Rounding/precision**: none.
- **User-visible output**: `"DECLINED\nLoan amount exceeds $5,000,000 desk limit; refer to Credit Committee."`
- **Order**: rule 2.

<a name="br-elg-003"></a>
### BR-ELG-003 — Term limits by product

- **Statement**: Term must be at least 12 months and at most the product maximum:
  TERM 120, EQUIP 84, LOC 36.
- **Source**: `src/LendingDesk/Forms/LoanApplicationForm.cs:95-100`
- **Inputs**: `product` (combo box: `TERM`/`LOC`/`EQUIP`), `termMonths` (int).
- **Boundary**: `maxTerm = product == "EQUIP" ? 84 : (product == "TERM" ? 120 : 36)`.
  Reject when `termMonths < 12 || termMonths > maxTerm` — both boundaries **inclusive
  pass** (12 passes, `maxTerm` passes). Note the ternary makes **LOC the fall-through**:
  any product string that is not `EQUIP` or `TERM` gets 36 (unreachable from the UI,
  which offers only the three values — BR-UI-012).
- **Rounding/precision**: integer months, no rounding.
- **User-visible output**: `"DECLINED\nTerm must be between 12 and {maxTerm} months for product {product}."`
  — `maxTerm` and `product` interpolated with `string` concatenation, e.g.
  `"Term must be between 12 and 36 months for product LOC."`
- **Order**: rule 3.

<a name="br-elg-004"></a>
### BR-ELG-004 — Minimum credit score by product

- **Statement**: Credit score must meet the product floor: TERM 640, LOC 660, EQUIP 620.
- **Source**: `src/LendingDesk/Forms/LoanApplicationForm.cs:103-110`
- **Inputs**: `product`, `creditScore` (int).
- **Boundary**: `minScore` starts at 640, is overwritten to 660 for `LOC` and 620 for
  `EQUIP` (sequential `if`s, not `else if`, but mutually exclusive so behaviour is
  unambiguous). Reject when `creditScore < minScore` (strict) — the floor value itself
  passes. 640 is also the default for any non-`LOC`/non-`EQUIP` product.
- **Rounding/precision**: integer; no clamping to a valid FICO range (a score of 0 or
  9999 is accepted if it passes the comparison).
- **User-visible output**: `"DECLINED\nCredit score {creditScore} below product minimum of {minScore}."`
- **Order**: rule 4. Duplicated thresholds: see [BR-PQL-001](#br-pql-001) and [§11](#11-duplicated--conflicting-thresholds).

<a name="br-elg-005"></a>
### BR-ELG-005 — Debt-to-income cap

- **Statement**: (existing monthly debt service + estimated payment on the requested loan
  at the product **base** rate) ÷ (annual income ÷ 12) must not exceed 0.40 for LOC or
  0.45 for TERM/EQUIP.
- **Source**: `src/LendingDesk/Forms/LoanApplicationForm.cs:113-120`
- **Inputs**: `amount`, `termMonths`, `product`, `monthlyDebt`, `annualIncome`.
- **Computation** (exact):
  1. `estPayment = LoanCalculator.MonthlyPayment(amount, LoanCalculator.GetBaseRate(product), termMonths)`
     — the **base rate** ([BR-PRC-001](#br-prc-001)), *not* the risk-adjusted priced rate
     ([BR-PRC-005](#br-prc-005)). `estPayment` is already rounded to 2 dp AwayFromZero by
     [BR-AMT-001](#br-amt-001).
  2. `dti = (monthlyDebt + estPayment) / (annualIncome / 12m)` — full `decimal` precision,
     **no rounding before the comparison**.
- **Boundary**: `maxDti = product == "LOC" ? 0.40m : 0.45m`; reject when `dti > maxDti`
  (strict) — `dti == maxDti` exactly passes. The comparison uses the unrounded `dti`, so a
  value that *displays* as `0.450` can still be declined (e.g. `0.4504`) or pass
  (e.g. `0.4496`).
- **Rounding/precision**: comparison unrounded; display rounds to 3 dp via
  `ToString("0.000")` (away-from-zero at the midpoint, verified `0.4005 → "0.401"`);
  persistence rounds to 4 dp with **`ToEven`** ([BR-ELG-010](#br-elg-010)).
- **User-visible output**: `"DECLINED\nDTI {dti:0.000} exceeds maximum {maxDti:0.00}."`
  e.g. `"DTI 0.462 exceeds maximum 0.45."`
- **Quirks**: `annualIncome == 0` makes the denominator `0m` and raises
  `DivideByZeroException`, which is caught by the generic handler and surfaces as
  `"Unexpected error: Attempted to divide by zero."` (BR-UI-007, verified). Negative income
  produces a negative DTI, which passes.
- **Order**: rule 5.

<a name="br-elg-006"></a>
### BR-ELG-006 — Collateral value required

- **Statement**: A positive collateral value is required for every product, including LOC.
- **Source**: `src/LendingDesk/Forms/LoanApplicationForm.cs:123-127`
- **Inputs**: `collateral` (decimal).
- **Boundary**: reject when `collateral <= 0m` (inclusive of 0) — i.e. pass requires
  `collateral > 0` strictly.
- **User-visible output**: `"DECLINED\nCollateral value required."`
- **Order**: rule 6 — it precedes the LTV division, so LTV never divides by zero.

<a name="br-elg-007"></a>
### BR-ELG-007 — LTV cap by product

- **Statement**: Requested amount ÷ collateral value must not exceed TERM 0.90,
  EQUIP 0.85, LOC 0.80.
- **Source**: `src/LendingDesk/Forms/LoanApplicationForm.cs:128-134`
- **Inputs**: `amount`, `collateral`, `product`.
- **Computation**: `ltv = amount / collateral` at full `decimal` precision;
  `maxLtv = product == "TERM" ? 0.90m : (product == "EQUIP" ? 0.85m : 0.80m)` — LOC is the
  fall-through branch.
- **Boundary**: reject when `ltv > maxLtv` (strict); `ltv == maxLtv` passes.
- **Rounding/precision**: comparison unrounded; display `ToString("0.000")`; persistence
  4 dp `ToEven` ([BR-ELG-010](#br-elg-010)).
- **User-visible output**: `"DECLINED\nLTV {ltv:0.000} exceeds maximum {maxLtv:0.00} for {product}."`
  e.g. `"LTV 0.913 exceeds maximum 0.90 for TERM."`
- **Order**: rule 7.

<a name="br-elg-008"></a>
### BR-ELG-008 — LOC minimum operating history

- **Statement**: Lines of credit require at least 2 years in business; other products have
  no operating-history requirement.
- **Source**: `src/LendingDesk/Forms/LoanApplicationForm.cs:137-141`
- **Inputs**: `product`, `yearsInBusiness` (int).
- **Boundary**: reject when `product == "LOC" && yearsInBusiness < 2` (strict) — 2 passes.
  The value is taken from the form, **not** from `BORROWER.YEARS_IN_BUSINESS`.
- **User-visible output**: `"DECLINED\nLines of credit require at least 2 years in business."`
- **Order**: rule 8 — last decline gate.

<a name="br-elg-009"></a>
### BR-ELG-009 — Overall eligibility decision and result strings

- **Statement**: An application is approved for underwriting only if it passes
  BR-ELG-001..008 in order; approval persists the application ([BR-ELG-010](#br-elg-010))
  and shows the DTI, LTV and estimated payment. Any single failure declines with that
  rule's reason and nothing is persisted.
- **Source**: `src/LendingDesk/Forms/LoanApplicationForm.cs:69-165` (approval path
  `:143-147`, `Reject` helper `:161-165`).
- **Exact approval string** (`lblResult.Text`, fore colour `Color.DarkGreen`):
  ```
  APPROVED FOR UNDERWRITING
  DTI: {dti:0.000}   LTV: {ltv:0.000}
  Est. payment at base rate: {estPayment:C2}
  ```
  Concatenated as `"APPROVED FOR UNDERWRITING\nDTI: " + dti.ToString("0.000") + "   LTV: " + ltv.ToString("0.000") + "\nEst. payment at base rate: " + estPayment.ToString("C2")`
  — three spaces between the DTI and LTV segments, `\n` (not `\r\n`) separators.
- **Exact decline string**: `"DECLINED\n" + reason`, fore colour `Color.Firebrick`.
- **Initial state**: `"Enter application details and press Submit."` with the default
  fore colour (`src/LendingDesk/Forms/LoanApplicationForm.cs:51`).
- **Observable ordering**: the panel colour is set **after** `SaveApplication` on the
  approval path, so a database failure leaves the previous panel text/colour untouched and
  raises the error box of BR-UI-007.
- **No re-evaluation**: there is no "warnings" concept; rules are pass/fail only, and no
  rule is evaluated after the first failure.

<a name="br-elg-010"></a>
### BR-ELG-010 — Approved-application persistence

- **Statement**: On approval the application is inserted into `LOAN_APPLICATION` with a
  sequence-generated id, status `SUBMITTED`, `SYSDATE` creation timestamp, and DTI/LTV
  rounded to 4 decimal places.
- **Source**: `src/LendingDesk/Forms/LoanApplicationForm.cs:143` (call), `:167-181` (SQL);
  executed through `Data/OracleDb.cs:43-52`.
- **Exact SQL** (`BindByName = true`):
  ```sql
  INSERT INTO LOAN_APPLICATION
    (APP_ID, BORROWER_ID, PRODUCT_TYPE, AMOUNT, TERM_MONTHS, CREDIT_SCORE, DTI, LTV, STATUS, CREATED_AT)
  VALUES
    (SEQ_LOAN_APPLICATION.NEXTVAL, :bid, :prod, :amt, :term, :score, :dti, :ltv, 'SUBMITTED', SYSDATE)
  ```
- **Inputs/binding**: `:bid = int.Parse(txtBorrowerId.Text)` (parsed **here**, not with the
  other fields — see [BR-ELG-011](#br-elg-011)); `:dti = Math.Round(dti, 4)` and
  `:ltv = Math.Round(ltv, 4)` — **default `MidpointRounding.ToEven`**, the only
  banker's-rounding site in the codebase (everything else is `AwayFromZero`).
- **Boundaries/precision**: `DTI`/`LTV` columns are `NUMBER(6,4)`, so a DTI ≥ 100 or an
  LTV ≥ 100 raises `ORA-01438` (value larger than specified precision) surfaced through
  BR-UI-007. `STATUS` is the literal `'SUBMITTED'` (the column default is the same value —
  [BR-DAT-002](#br-dat-002)). `CREATED_AT` is **database** `SYSDATE`, not client time.
- **Not persisted**: annual income, monthly debt, collateral value, years in business, the
  estimated payment, the priced rate and the origination fee. Declined applications are
  **never** written (the seeded `DECLINED` row `database/seed/seed_data.sql:15` can only
  have come from outside this application).
- **Auto-commit**: `OracleDb.Execute` opens a fresh connection, runs `ExecuteNonQuery` and
  disposes it, relying on the provider's implicit commit; there is no explicit transaction.

<a name="br-elg-011"></a>
### BR-ELG-011 — Application input parsing and error handling

- **Statement**: All numeric application fields are parsed with `CurrentCulture`
  `decimal.Parse`/`int.Parse` before any rule runs; a malformed value aborts submission
  with a validation message box and no rule output.
- **Source**: `src/LendingDesk/Forms/LoanApplicationForm.cs:71-80` (parse block),
  `:149-158` (handlers), `:174` (borrower id parsed late).
- **Exact behaviour**:
  - Parse order: product (combo `SelectedItem.ToString()`), amount, term, annual income,
    monthly debt, credit score, collateral value, years in business.
  - Empty or non-numeric → `FormatException` → box `"One or more fields contain invalid numbers."`
    caption `"Validation"`, `MessageBoxButtons.OK`, `MessageBoxIcon.Warning`; result panel unchanged.
  - Values exceeding the target type → `OverflowException`, **not** a `FormatException`, so
    it is caught by the generic handler as `"Unexpected error: {message}"` (caption
    `"Error"`, `MessageBoxIcon.Error`).
  - Thousands separators and a leading currency symbol are **not** accepted by
    `decimal.Parse` with default `NumberStyles.Number` for the currency symbol
    (`"$1,000"` → `FormatException`; `"1,000"` parses under en-US).
  - `txtBorrowerId` is parsed **after** all eligibility rules pass, inside
    `SaveApplication`; a non-numeric borrower id therefore shows the *validation* box even
    though the application was otherwise approved, and no approval text is shown
    (preserved quirk, [§12](#12-preserved-legacy-bugs)).
- **No trimming, no range checks, no cross-field validation** beyond the rules above.

---

## 4. Pre-qualification (BR-PQL)

<a name="br-pql-001"></a>
### BR-PQL-001 — Borrower-lookup pre-qualification hint bands

- **Statement**: Selecting a borrower row shows the products the borrower is pre-qualified
  for, derived from credit score alone: ≥660 all three, ≥640 TERM+EQUIP, ≥620 EQUIP only,
  otherwise none.
- **Source**: `src/LendingDesk/Forms/BorrowerLookupForm.cs:54-76`, bands at `:65-68`;
  wired via `grid.SelectionChanged` at `:32`.
- **Inputs**: `CREDIT_SCORE` of the selected grid row (`Convert.ToInt32`).
- **Exact bands** (evaluated top-down, inclusive `>=`, first match wins):

  | Condition | `prequal` value |
  |---|---|
  | `score >= 660` | `TERM, LOC, EQUIP` |
  | `score >= 640` | `TERM, EQUIP` |
  | `score >= 620` | `EQUIP only` |
  | otherwise | `None — refer to special assets` (em dash U+2014) |

- **Rounding/precision**: integer conversion; `Convert.ToInt32` **rounds** a non-integer
  `CREDIT_SCORE` half-to-even, and throws on `DBNull` (swallowed, see below).
- **User-visible output**: `lblEligibility.Text = "Pre-qualified products: " + prequal`, in a
  `BorderStyle.FixedSingle` label; no colour change.
- **Known quirk (LEND-3987)**: the 660/640/620 thresholds are a **manual copy** of
  [BR-ELG-004](#br-elg-004) (comment at `:62-63`, "keep in sync manually!"). They agree
  today but are two independent code paths — see [§11](#11-duplicated--conflicting-thresholds).
- **Second quirk**: the hint ignores amount, term, DTI, LTV, collateral and the LOC
  2-years-in-business rule, so a borrower shown as pre-qualified for LOC can still be
  declined by [BR-ELG-008](#br-elg-008). Any exception (including no `CREDIT_SCORE` cell)
  blanks the label silently (`:72-75`, [BR-UI-008](#br-ui-008)).

<a name="br-pql-002"></a>
### BR-PQL-002 — Borrower search semantics and loan count

- **Statement**: The lookup searches borrowers by name or tax id using a
  `%term%` contains match, and reports a per-borrower loan count labelled `ACTIVE_LOANS`.
- **Source**: `src/LendingDesk/Forms/BorrowerLookupForm.cs:41-51`, wired at `:25`.
- **Exact behaviour**: `term = "%" + txtSearch.Text.Trim().ToUpperInvariant() + "%"`, then

  ```sql
  SELECT B.BORROWER_ID, B.LEGAL_NAME, B.TAX_ID, B.CREDIT_SCORE, B.DEPOSIT_BALANCE,
         B.YEARS_IN_BUSINESS,
         (SELECT COUNT(*) FROM LOAN L WHERE L.BORROWER_ID = B.BORROWER_ID) AS ACTIVE_LOANS
  FROM BORROWER B
  WHERE UPPER(B.LEGAL_NAME) LIKE :term OR B.TAX_ID LIKE :term
  ORDER BY B.LEGAL_NAME
  ```
- **Quirks**: the name side is case-insensitive (`UPPER`) but the **tax id side is not**,
  and the search term is upper-cased, so a lower-case tax id can never match; an empty
  search returns every borrower (`%%`); user-typed `%` or `_` act as wildcards; and
  `ACTIVE_LOANS` counts **all** `LOAN` rows for the borrower regardless of
  `LOAN.STATUS`, so closed/charged-off loans are counted as active. Ordering is by
  `LEGAL_NAME` under the database collation.

---

## 5. Pricing (BR-PRC)

All in `src/LendingDesk/Core/LoanCalculator.cs` (a `static` class, no state), consumed by
`PricingForm.btnPrice_Click` and — for the base rate only — by
[BR-ELG-005](#br-elg-005).

<a name="br-prc-001"></a>
### BR-PRC-001 — Base rate by product

- **Statement**: Each product has a fixed annual base rate in percent.
- **Source**: `src/LendingDesk/Core/LoanCalculator.cs:17-26`
- **Values**: `TERM 6.50`, `LOC 7.25`, `EQUIP 6.90` (`decimal`, exact).
- **Boundary**: exact, case-sensitive `switch` on the product string; anything else →
  [BR-PRC-007](#br-prc-007).
- **Rounding**: none.

<a name="br-prc-002"></a>
### BR-PRC-002 — Risk spread by credit score

- **Source**: `src/LendingDesk/Core/LoanCalculator.cs:28-35`
- **Bands** (top-down, first match wins, all `>=` inclusive):

  | Condition | Spread (pp) |
  |---|---|
  | `creditScore >= 760` | `0.00` |
  | `creditScore >= 720` | `0.35` |
  | `creditScore >= 680` | `0.85` |
  | `creditScore >= 640` | `1.60` |
  | otherwise (`< 640`) | `2.75` |

- **Verified boundaries**: 639→2.75, 640→1.60, 679→1.60, 680→0.85, 719→0.85, 720→0.35,
  759→0.35, 760→0.00. No upper clamp (850 → 0.00) and no lower clamp (300 → 2.75).
- **Rounding**: none (exact `decimal` constants).

<a name="br-prc-003"></a>
### BR-PRC-003 — LTV pricing adjustment

- **Source**: `src/LendingDesk/Core/LoanCalculator.cs:37-43`
- **Inputs**: `ltv` as a **fraction** (0–1 scale; the pricing screen field is labelled
  "LTV (0-1)"), typed by the user — it is *not* derived from amount ÷ collateral here.
- **Bands** (top-down, first match wins, `<=` inclusive):

  | Condition | Adjustment (pp) |
  |---|---|
  | `ltv <= 0.60` | `-0.15` |
  | `ltv <= 0.75` | `0.00` |
  | `ltv <= 0.85` | `+0.40` |
  | otherwise (`> 0.85`) | `+0.90` |

- **Verified boundaries**: 0.60→-0.15, 0.6001→0.00, 0.75→0.00, 0.7501→0.40, 0.85→0.40,
  0.8501→0.90. Zero and negative LTV fall in the first band (`-0.15`); values above 1
  fall in the last (`+0.90`).
- **Rounding**: comparisons use the value as parsed, at full `decimal` precision.

<a name="br-prc-004"></a>
### BR-PRC-004 — Relationship (deposit) discount

- **Source**: `src/LendingDesk/Core/LoanCalculator.cs:45-50`
- **Bands** (top-down, `>=` inclusive): `>= 250,000 → 0.25`, `>= 100,000 → 0.10`,
  otherwise `0.00`. Verified: 99,999.99→0.00, 100,000→0.10, 249,999.99→0.10, 250,000→0.25.
- **Inputs**: deposit balance in dollars (pricing screen field; blank → 0 per
  [BR-UI-014](#br-ui-014)). Not read from `BORROWER.DEPOSIT_BALANCE`.
- **Sign**: the returned value is **subtracted** in [BR-PRC-005](#br-prc-005).

<a name="br-prc-005"></a>
### BR-PRC-005 — Priced rate

- **Statement**: priced rate = base rate + risk spread + LTV adjustment − relationship
  discount, then floored at 4.00, capped at 12.50, then rounded to 2 dp away from zero.
- **Source**: `src/LendingDesk/Core/LoanCalculator.cs:52-61`; constants `RateFloor = 4.00m`,
  `RateCeiling = 12.50m` at `:13-14`.
- **Exact evaluation order** (observable in the floor/cap interaction):
  1. `rate = GetBaseRate(p) + GetRiskSpread(s) + GetLtvAdjustment(l) - GetRelationshipDiscount(d)`
  2. `if (rate < RateFloor) rate = RateFloor;` — strict `<`, so exactly 4.00 is untouched
  3. `if (rate > RateCeiling) rate = RateCeiling;` — strict `>`, so exactly 12.50 is untouched
  4. `return Math.Round(rate, 2, MidpointRounding.AwayFromZero);`
- **Rounding/precision**: all-`decimal` arithmetic (no `double`); rounding happens **after**
  clamping, so the floor/cap can never be violated by rounding. With the current constants
  every reachable sum already has ≤2 dp, so step 4 is a no-op today — it must still be
  reproduced because the constants are policy inputs.
- **Reachable extremes** (verified): min `TERM/≥760/ltv≤0.60/deposits≥250k = 6.10`;
  max `LOC/<640/ltv>0.85/no deposits = 10.90`. **Neither the floor nor the ceiling is
  reachable** with today's tables — they are defensive.
- **User-visible output**: `"Rate: " + rate.ToString("0.00") + " %"` (space before `%`) —
  [BR-UI-001](#br-ui-001).

<a name="br-prc-006"></a>
### BR-PRC-006 — Origination fee by product

- **Source**: `src/LendingDesk/Core/LoanCalculator.cs:63-85`
- **Rules** (rounding applied **before** the min/cap clamps):

  | Product | Rate | Minimum | Maximum | Source |
  |---|---|---|---|---|
  | `TERM` | 1.00 % (`0.0100m`) | $500 | **$25,000** | `:68-72` |
  | `LOC` | 0.75 % (`0.0075m`) | $350 | none | `:73-77` |
  | `EQUIP` | 1.25 % (`0.0125m`) | $500 | none | `:77-80` |

- **Boundaries**: `fee = Math.Round(amount * rate, 2, MidpointRounding.AwayFromZero)`;
  then `if (fee < min) fee = min;` (strict) and, for TERM only,
  `if (fee > 25000m) fee = 25000m;` (strict). Unknown product →
  [BR-PRC-007](#br-prc-007).
- **Verified**: TERM 25,000→500; TERM 2,500,000→25,000 (cap binds from an amount of
  $2.5 m upward); LOC 25,000→350; LOC 5,000,000→37,500 (uncapped);
  EQUIP 46,666.67→583.33; EQUIP 5,000,000→62,500 (uncapped).
- **User-visible output**: `"Origination fee: " + fee.ToString("C2")`.
- **Note**: the fee is displayed only; it is not persisted by this application
  (`LOAN.ORIG_FEE` is populated outside it).

<a name="br-prc-007"></a>
### BR-PRC-007 — Unknown product type rejection

- **Statement**: Any product string other than `TERM`, `LOC`, `EQUIP` (exact case) is
  rejected by the pricing and fee functions.
- **Source**: `src/LendingDesk/Core/LoanCalculator.cs:24` (`GetBaseRate`), `:82`
  (`CalcOriginationFee`).
- **Exact behaviour**: `throw new ArgumentException("Unknown product type: " + productType)`
  — message verified as `Unknown product type: XYZ`.
- **Reachability**: unreachable through the UI (drop-down list only, BR-UI-012) but part of
  the contract for the service layer; note it is **not** caught by
  `PricingForm.btnPrice_Click`, which catches only `FormatException`
  ([BR-UI-003](#br-ui-003)). By contrast the eligibility screen's term/score/LTV/DTI logic
  silently treats unknown products as LOC-like fall-throughs
  ([BR-ELG-003](#br-elg-003), [BR-ELG-007](#br-elg-007)).

---

## 6. Amortization (BR-AMT)

<a name="br-amt-001"></a>
### BR-AMT-001 — Monthly payment

- **Statement**: Level monthly payment on an ordinary annuity, or straight-line principal
  when the rate is exactly zero, rounded to cents away from zero.
- **Source**: `src/LendingDesk/Core/LoanCalculator.cs:87-99`
- **Inputs**: `principal` (decimal), `annualRatePct` (decimal, percent, e.g. `7.25`),
  `termMonths` (int).
- **Exact algorithm**:
  1. `termMonths <= 0` → [BR-AMT-003](#br-amt-003).
  2. **Zero-rate branch**: `if (annualRatePct == 0m) return Math.Round(principal / termMonths, 2, AwayFromZero);`
     — exact equality test against zero; a rate of `0.0001` takes the annuity branch.
  3. `i = annualRatePct / 100m / 12m` (decimal, e.g. `7.25 → 0.0060416666666666666666666667`).
  4. **`double` round-trip (preserved VB6 behaviour, LEND-4471)**:
     `decimal pow = (decimal)Math.Pow((double)(1m + i), termMonths);`
     — `1 + i` is converted to `double` (≈17 significant digits), `Math.Pow` is binary64,
     and the result is converted back to `decimal`, keeping ~15 significant digits
     (verified `(1.0060416666666666666666666667)^84 → 1.65859867491189`). This is the
     **only** floating-point step and the migration must reproduce it bit-for-bit.
  5. `payment = principal * i * pow / (pow - 1m)` (decimal).
  6. `return Math.Round(payment, 2, MidpointRounding.AwayFromZero);`
- **Verified values**: `250,000 @ 7.25 % × 36 → 7,747.88`; `450,000 @ 7.25 % × 84 → 6,846.83`;
  `25,000 @ 6.50 % × 12 → 2,157.41`; `100,000 @ 0 % × 12 → 8,333.33`;
  `100,000 @ 0 % × 7 → 14,285.71`.
- **Precision notes**: no intermediate rounding before step 6; a negative rate is accepted
  and produces a mathematically valid (possibly negative) payment; very small principals
  can round to `0.00` (see [BR-AMT-002](#br-amt-002) quirks).
- **Consumers**: [BR-ELG-005](#br-elg-005) (at the base rate),
  `PricingForm` (at the priced rate), `BuildSchedule`.

<a name="br-amt-002"></a>
### BR-AMT-002 — Amortization schedule

- **Statement**: Month-by-month schedule of payment, interest, principal and closing
  balance, with interest rounded each period and all rounding drift absorbed by the final
  payment.
- **Source**: `src/LendingDesk/Core/LoanCalculator.cs:101-134`; row shape
  `AmortizationRow` at `:137-144`.
- **Exact algorithm** per period `1..termMonths`:
  1. `payment = MonthlyPayment(principal, annualRatePct, termMonths)` (once, before the loop).
  2. `i = annualRatePct / 100m / 12m` (decimal; **no** `double` here).
  3. `interest = Math.Round(balance * i, 2, AwayFromZero)` — rounded **every** period.
  4. `principalPortion = payment - interest`; `actualPayment = payment`.
  5. **Final/early-termination branch** — `if (period == termMonths || principalPortion >= balance)`
     (note `>=`, inclusive): `principalPortion = balance; actualPayment = balance + interest;`
  6. `balance -= principalPortion`.
  7. Row emitted with `Payment = Math.Round(actualPayment, 2, AwayFromZero)`,
     `Interest = interest` (already rounded), `Principal = Math.Round(principalPortion, 2, AwayFromZero)`,
     `Balance = Math.Round(balance, 2, AwayFromZero)`.
  8. `if (balance <= 0m) break;` — inclusive, so the schedule **can be shorter than
     `termMonths`** when the early-termination branch fires early.
- **Verified**: `450,000 @ 7.25 % × 84` → 84 rows; period 1 `pay 6846.83 / int 2718.75 /
  prin 4128.08 / bal 445,871.92`; period 84 `pay 6847.19 / int 41.12 / prin 6806.07 /
  bal 0.00` (final payment differs from the level payment by the absorbed drift).
  `1,000 @ 0 % × 3` → `333.33, 333.33, 333.34` (final period absorbs 1 cent).
  Early termination verified with `principal 100 @ 23.00 % × 120` → **119 rows** (the
  `principalPortion >= balance` branch fires in period 119 and the `balance <= 0` break
  ends the schedule one period early).
- **Precision notes**: `Interest` is stored pre-rounded (step 3) and re-used in step 5, so
  the final `Payment` inherits that rounding; `Balance` can only reach exactly `0.00`
  through the absorption branch. Interest is computed on the **closing balance of the
  previous period** (no day-count, 1/12 of the annual rate, no 30/360 or actual/365).
- **Consumers**: pricing grid ([BR-UI-002](#br-ui-002)), and the PL/SQL replica
  [BR-DAT-010](#br-dat-010) that generated the persisted `PAYMENT_SCHEDULE` rows read by
  [BR-SVC-002](#br-svc-002) and [BR-UI-009](#br-ui-009).

<a name="br-amt-003"></a>
### BR-AMT-003 — Non-positive term rejection

- **Source**: `src/LendingDesk/Core/LoanCalculator.cs:89`
- **Behaviour**: `termMonths <= 0` (inclusive of 0) →
  `ArgumentException("termMonths must be positive")` (message verified). Not caught by
  `PricingForm` ([BR-UI-003](#br-ui-003)); on the application screen a term below 12 is
  already declined by [BR-ELG-003](#br-elg-003) before any payment is computed, so this is
  reachable only from the pricing screen.

---

## 7. Servicing — in-database logic (BR-SVC)

`PKG_LENDING` is the only stored program unit in the schema, and the deployed body is
byte-for-byte the repository file (verified against `USER_SOURCE`,
[BR-DAT-008](#br-dat-008)).

<a name="br-svc-001"></a>
### BR-SVC-001 — Late fee

- **Statement**: No fee within a 10-day grace period; after that, 5 % of the scheduled
  payment, with a $25 minimum and a $150 cap.
- **Source**: `database/plsql/pkg_lending.sql:20-39`; called from
  `src/LendingDesk/Data/OracleDb.cs:54-68` and `src/LendingDesk/Forms/PricingForm.cs:110`.
- **Inputs**: `p_payment_amt IN NUMBER`, `p_days_late IN NUMBER`.
- **Exact algorithm and boundaries**:
  1. `IF p_days_late <= 10 THEN RETURN 0;` — **inclusive** grace: day 10 is free, day 11 is
     the first chargeable day. Zero and negative day counts also return 0.
  2. `v_fee := ROUND(p_payment_amt * 0.05, 2);` — Oracle `ROUND`, half **away from zero**
     (verified `ROUND(2.005,2) = 2.01`), on `NUMBER` (base-10, 38 digits) — *not* IEEE
     `BINARY_DOUBLE`.
  3. `IF v_fee < 25 THEN v_fee := 25; ELSIF v_fee > 150 THEN v_fee := 150; END IF;` —
     both comparisons strict; `ELSIF` makes the branches exclusive (harmless because
     25 < 150).
  4. `RETURN v_fee;`
- **Verified against the live database**: `(500, 10) → 0`; `(500, 11) → 25`;
  `(400, 11) → 25` (5 % = 20 lifted to the minimum); `(500.10, 11) → 25.01`;
  `(1000.05, 20) → 50` (`50.0025` rounds to `50.00`); `(3000, 11) → 150`;
  `(3000.20, 11) → 150`; `(500, 0) → 0`; `(500, -5) → 0`; **`(-500, 20) → 25`**.
- **Quirks**: a zero or negative payment amount still yields the $25 minimum (the minimum
  is applied unconditionally after the grace test); the fee thresholds are amount-only —
  no product, borrower or state variation. A `NULL` argument returns `NULL`: `NULL <= 10` is
  unknown so the grace test falls through, `ROUND(NULL*0.05,2)` is `NULL`, and neither
  clamp comparison is true, so `NULL` is returned. The C# caller cannot represent that as a
  `decimal` ([BR-SVC-003](#br-svc-003)) and surfaces an error box
  (`"Late fee lookup failed: ..."`, [BR-UI-004](#br-ui-004)); the exact exception type was
  not exercised because the UI cannot send `NULL`.
- **Precision**: 2 dp; the caller displays it with `C2`.

<a name="br-svc-002"></a>
### BR-SVC-002 — Payoff quote

- **Statement**: Payoff = remaining principal at the last due date on or before the as-of
  date + simple interest accrued since that date (actual/365, floored at 0) + the sum of
  all late fees recorded for the loan, rounded to cents.
- **Source**: `database/plsql/pkg_lending.sql:43-77`; called from
  `src/LendingDesk/Data/OracleDb.cs:70-84` and `src/LendingDesk/Forms/StatementsForm.cs:74`.
- **Inputs**: `p_loan_id IN NUMBER`, `p_as_of IN DATE`.
- **Exact algorithm**:
  1. `SELECT L.ANNUAL_RATE INTO v_rate FROM LOAN WHERE LOAN_ID = p_loan_id;` — an unknown
     loan id raises `NO_DATA_FOUND` (`ORA-01403`), which is **not** handled in PL/SQL and
     surfaces as `"Payoff lookup failed: ..."` ([BR-UI-011](#br-ui-011)).
  2. `SELECT MIN(PS.BALANCE_AFTER), MAX(PS.DUE_DATE) INTO v_balance, v_last_due FROM PAYMENT_SCHEDULE PS WHERE PS.LOAN_ID = p_loan_id AND PS.DUE_DATE <= p_as_of;`
     — the filter is **inclusive** (`<=`). The two aggregates are independent: `MIN` of the
     balance column and `MAX` of the due-date column need not come from the same row; the
     rule is only correct because [BR-AMT-002](#br-amt-002)/[BR-DAT-010](#br-dat-010)
     produce monotonically decreasing balances.
  3. Fallback when no schedule row qualifies (`v_balance IS NULL`, i.e. the as-of date
     precedes the first due date): two separate `SELECT`s set `v_balance = L.PRINCIPAL` and
     `v_last_due = L.FUNDED_DATE`.
  4. `v_accrued := ROUND(v_balance * (v_rate / 100) * (p_as_of - v_last_due) / 365, 2);`
     — `DATE` subtraction yields **days as a NUMBER** (fractional if the dates carry a time
     component; the client passes a date-only value, [BR-SVC-004](#br-svc-004)).
     Actual/365, simple interest, no compounding, no 30/360.
  5. `IF v_accrued < 0 THEN v_accrued := 0; END IF;` — strict; floors negative accrual
     (reachable only through the step-3 fallback when `p_as_of < FUNDED_DATE`).
  6. `SELECT NVL(SUM(P.LATE_FEE), 0) INTO v_late_fees FROM PAYMENT WHERE P.LOAN_ID = p_loan_id;`
     — **all** recorded late fees, regardless of whether they were paid and regardless of
     period or date, despite the header comment saying "unpaid late fees".
  7. `RETURN ROUND(v_balance + v_accrued + v_late_fees, 2);` — Oracle `ROUND`,
     half-away-from-zero, applied a second time (accrual is already 2 dp).
- **Verified against the live database** (as-of `SYSDATE`, 2026-08-19):
  loan 1 → `135188.49`; loan 2 → `21104.79` (includes the `150.00` late fee of
  `database/seed/seed_data.sql:28`); loan 3 → `400409.76`; **loan 4 → `0`**;
  loan 5 → `83100.87`; and `GET_PAYOFF_AMOUNT(1, DATE '2021-04-01')` (before funding on
  2021-04-30) → `450000` exactly, confirming both the fallback and the accrual floor.
- **Quirks**: a fully amortized loan whose final scheduled balance is `0.00` yields a
  payoff of **`0`** (verified loan 4) — plus late fees if any — because the quote is
  schedule-driven and ignores `LOAN.STATUS` and actual `PAYMENT` history. Interest accrues
  from the last *scheduled* due date, not the last *paid* date, so a delinquent loan
  under-accrues. No unpaid-principal reconciliation against `PAYMENT.AMOUNT` is performed.

<a name="br-svc-003"></a>
### BR-SVC-003 — Stored-function invocation and return marshalling

- **Statement**: Both servicing functions are invoked as Oracle stored functions with an
  explicit `ReturnValue` parameter, one fresh connection per call, and the result is
  converted through its string form.
- **Source**: `src/LendingDesk/Data/OracleDb.cs:54-68` (`CalcLateFee`), `:70-84`
  (`GetPayoffAmount`), infrastructure `:10-52`.
- **Exact behaviour**:
  - `CommandType.StoredProcedure` with `CommandText = "PKG_LENDING.CALC_LATE_FEE"` /
    `"PKG_LENDING.GET_PAYOFF_AMOUNT"`; `RETURN_VALUE` (`OracleDbType.Decimal`,
    `ParameterDirection.ReturnValue`) added **first**, then `p_payment_amt`/`p_days_late`
    (`Decimal`/`Int32`) or `p_loan_id`/`p_as_of` (`Int32`/`Date`).
  - Invoked with `ExecuteNonQuery()`; the value is read as
    `Convert.ToDecimal(ret.Value.ToString())` — a **round-trip through the string form**
    using `CurrentCulture`. A `NULL` function result therefore cannot be represented (the
    call fails rather than yielding 0 — exception type not exercised), and a culture whose
    decimal separator differs from the provider's output raises `FormatException`.
  - `Query`/`Execute` set `BindByName = true` (parameters bound by name, not position) and
    open/dispose a connection per call — no pooling configuration, no transaction, no
    command timeout, and no retry.
  - Missing `LendingDb` connection string → `InvalidOperationException("LendingDb connection string missing from app.config")` (`:15`).

<a name="br-svc-004"></a>
### BR-SVC-004 — Payoff as-of date

- **Statement**: The payoff quote is always taken as of the **client machine's local
  today**, never a user-chosen date.
- **Source**: `src/LendingDesk/Forms/StatementsForm.cs:74-75`
- **Exact behaviour**: `OracleDb.GetPayoffAmount(int.Parse(txtLoanId.Text), DateTime.Today)`
  — midnight local time, bound as `OracleDbType.Date` (whole days, so the day-count in
  [BR-SVC-002](#br-svc-002) step 4 is an integer). The same value is echoed in the label
  through `DateTime.Today.ToShortDateString()` ([BR-UI-011](#br-ui-011)). A workstation
  with a wrong clock or a different time zone therefore changes the quote.

---

## 8. UI-level behaviour and formatting (BR-UI)

Every `+=` event wire-up in `src/LendingDesk/Forms/*.cs` is accounted for here or in the
rule that owns its logic: `MainForm.cs:33,36,39,42` ([BR-UI-013](#br-ui-013));
`LoanApplicationForm.cs:46` ([BR-ELG-009](#br-elg-009));
`PricingForm.cs:42` ([BR-UI-001](#br-ui-001)/[BR-UI-002](#br-ui-002)), `:54`
([BR-UI-004](#br-ui-004)); `BorrowerLookupForm.cs:25` ([BR-PQL-002](#br-pql-002)), `:32`
([BR-PQL-001](#br-pql-001)); `StatementsForm.cs:27` ([BR-UI-009](#br-ui-009)), `:29`
([BR-UI-010](#br-ui-010)), `:31` ([BR-SVC-004](#br-svc-004)/[BR-UI-011](#br-ui-011)).
(`LoanApplicationForm.cs:64` and `PricingForm.cs:73` are `y += 34/32` layout statements,
not event wire-ups.)

<a name="br-ui-001"></a>
### BR-UI-001 — Pricing screen output strings

- **Source**: `src/LendingDesk/Forms/PricingForm.cs:76-95`
- **Exact strings**:
  - `lblRate.Text = "Rate: " + rate.ToString("0.00") + " %"` — two decimals always, single
    space before `%`; label is bold 10 pt Microsoft Sans Serif (`:48`).
  - `lblFee.Text = "Origination fee: " + fee.ToString("C2")`
  - `lblPayment.Text = "Monthly payment: " + payment.ToString("C2")`
- **Evaluation order**: rate → fee → payment; the payment uses the **priced** rate
  ([BR-PRC-005](#br-prc-005)), unlike [BR-ELG-005](#br-elg-005) which uses the base rate.
- **No colour change** on these labels; values persist until the next click.

<a name="br-ui-002"></a>
### BR-UI-002 — Pricing screen schedule grid

- **Source**: `src/LendingDesk/Forms/PricingForm.cs:95`, grid setup `:58-63`
- **Behaviour**: `grid.DataSource = LoanCalculator.BuildSchedule(amount, rate, termMonths)`
  — auto-generated columns in `AmortizationRow` property order: `Period`, `Payment`,
  `Interest`, `Principal`, `Balance` (`Core/LoanCalculator.cs:137-144`); read-only, no
  user-added rows, anchored to all four edges. Values render with the default `decimal`
  `ToString()` (no currency symbol, trailing scale as produced by the rounding steps of
  [BR-AMT-002](#br-amt-002), e.g. `0.00`). This raw rendering is what the CSV export
  copies verbatim ([BR-UI-010](#br-ui-010)).

<a name="br-ui-003"></a>
### BR-UI-003 — Pricing screen validation box

- **Source**: `src/LendingDesk/Forms/PricingForm.cs:76-101`
- **Behaviour**: only `FormatException` is caught → box `"One or more fields contain invalid numbers."`,
  caption `"Validation"`, `OK`, `Warning` — identical text to
  [BR-ELG-011](#br-elg-011). All other exceptions propagate unhandled to the WinForms
  message loop (unhandled-exception dialog / crash): notably
  `ArgumentException` from [BR-AMT-003](#br-amt-003) (term `<= 0`),
  `OverflowException` from `int.Parse`, and `DivideByZeroException` from a term of 0 in the
  zero-rate branch. Blank amount/term/score/LTV give `FormatException` (the validation box);
  a blank deposit box is legal ([BR-UI-014](#br-ui-014)).

<a name="br-ui-004"></a>
### BR-UI-004 — Late-fee display and error box

- **Source**: `src/LendingDesk/Forms/PricingForm.cs:104-118`
- **Behaviour**: `lblLateFee.Text = "Late fee: " + fee.ToString("C2")`; any exception →
  box `"Late fee lookup failed: " + ex.Message`, caption `"Error"`, `OK`, `Error` icon.
  `catch (Exception ex)` here is broad (unlike [BR-UI-003](#br-ui-003)), so parse failures,
  connection failures and `NULL` marshalling all land in the same box.
- **Days-late input**: `int.Parse(txtLateDays.Text)`; the value is passed through unchanged,
  including negatives (BR-SVC-001 returns 0).

<a name="br-ui-005"></a>
### BR-UI-005 — Late fee reuses the Loan Amount box (LEND-5102)

- **Statement**: The "Late Fee (DB)" button takes the *payment amount* from the **Loan
  Amount ($)** text box, not from a scheduled payment.
- **Source**: `src/LendingDesk/Forms/PricingForm.cs:108`
  (`decimal payment = decimal.Parse(txtAmount.Text); // yes, reuses amount box; known quirk LEND-5102`)
- **Consequence**: with a realistic loan amount the 5 % calculation always exceeds the cap,
  so the displayed late fee is almost always `$150.00`. **Preserved as-is** — the modern
  implementation must keep the same input wiring if it reproduces this screen.

<a name="br-ui-006"></a>
### BR-UI-006 — Application result panel

- **Source**: `src/LendingDesk/Forms/LoanApplicationForm.cs:48-51`, `:144-147`, `:161-165`
- **Behaviour**: single `Label` (460 × 90, `BorderStyle.FixedSingle`) whose text is the
  approval or decline string of [BR-ELG-009](#br-elg-009);
  `ForeColor = Color.DarkGreen` on approval, `Color.Firebrick` on decline; the colour is
  **never reset** to the default after the first result, so the initial prompt text is only
  ever shown in the default colour. Line breaks are `\n`, which a WinForms `Label` renders
  as line breaks.

<a name="br-ui-007"></a>
### BR-UI-007 — Application error boxes

- **Source**: `src/LendingDesk/Forms/LoanApplicationForm.cs:149-158`
- **Behaviour**: `FormatException` → `"One or more fields contain invalid numbers."` /
  `"Validation"` / `OK` / `Warning`. Any other exception →
  `"Unexpected error: " + ex.Message` / `"Error"` / `OK` / `Error` — this is the path for
  `DivideByZeroException` (zero annual income), `OverflowException`, and every Oracle error
  from [BR-ELG-010](#br-elg-010) (e.g. `ORA-02291` invalid borrower id, `ORA-01438`
  DTI/LTV precision). In all error cases the result panel keeps its previous content.

<a name="br-ui-008"></a>
### BR-UI-008 — Pre-qualification label and silent blanking

- **Source**: `src/LendingDesk/Forms/BorrowerLookupForm.cs:34-36`, `:70`, `:72-75`
- **Behaviour**: bordered label (700 × 50) showing
  `"Pre-qualified products: " + prequal`; `catch { lblEligibility.Text = string.Empty; }`
  swallows **all** exceptions (e.g. `DBNull` credit score, missing column) leaving a blank
  panel with no error indication. Fires on every `SelectionChanged`, including the
  automatic selection after a search, and returns without changing the label when
  `SelectedRows.Count == 0`.

<a name="br-ui-009"></a>
### BR-UI-009 — Statements schedule load

- **Source**: `src/LendingDesk/Forms/StatementsForm.cs:45-51`
- **Exact SQL** (bound by name, `:id = int.Parse(txtLoanId.Text)`):
  ```sql
  SELECT PERIOD_NO, DUE_DATE, PAYMENT_AMT, INTEREST_AMT, PRINCIPAL_AMT, BALANCE_AFTER
  FROM PAYMENT_SCHEDULE WHERE LOAN_ID = :id ORDER BY PERIOD_NO
  ```
- **Behaviour**: bound to a read-only grid; column order and headers are exactly the six
  selected columns; an unknown loan id yields an empty grid (no message).
- **Quirk**: the handler has **no** `try/catch`, so a blank or non-numeric loan id raises an
  unhandled `FormatException` (and any Oracle error propagates) — unlike the payoff and
  late-fee handlers.

<a name="br-ui-010"></a>
### BR-UI-010 — CSV export format and destination

- **Source**: `src/LendingDesk/Forms/StatementsForm.cs:53-68`
- **Exact format**:
  - Guard: `grid.DataSource == null` → box `"Load a schedule first."` (no caption, OK only)
    and return. The guard checks the data source, not the row count.
  - Header line, verbatim: `PERIOD_NO,DUE_DATE,PAYMENT_AMT,INTEREST_AMT,PRINCIPAL_AMT,BALANCE_AFTER`
    terminated by `\r\n`.
  - One line per `grid.Rows` entry, cells in column order joined by `,` with `\r\n` after
    the last cell (so the file ends with a trailing `\r\n`).
  - Cell values are written via `StringBuilder.Append(object)` — i.e. `ToString()` under
    `CurrentCulture`, **no quoting, no escaping, no `NULL` handling** (a `DBNull` cell
    renders as an empty string; a value containing a comma corrupts the row; dates render
    in the short/general `DateTime` format of the current culture).
  - Destination: `Path.Combine(Path.GetTempPath(), "loan_" + txtLoanId.Text + "_schedule.csv")`
    — the **temp** directory, using the raw text-box text in the file name (no validation).
    The configured `StatementExportPath` ([BR-CFG-003](#br-cfg-003)) is **ignored**.
  - Confirmation box: `"Exported to " + path`, caption `"Export complete"`.
  - Existing files are overwritten (`File.WriteAllText`, UTF-8 without BOM).

<a name="br-ui-011"></a>
### BR-UI-011 — Payoff label format

- **Source**: `src/LendingDesk/Forms/StatementsForm.cs:70-81`
- **Exact string**: `"Payoff as of " + DateTime.Today.ToShortDateString() + ": " + payoff.ToString("C2")`
  (e.g. `Payoff as of 8/19/2026: $135,188.49` under en-US), in a bold 10 pt label.
  Any exception → box `"Payoff lookup failed: " + ex.Message`, caption `"Error"`, `OK`,
  `Error` icon (this is where `ORA-01403` for an unknown loan id surfaces).

<a name="br-ui-012"></a>
### BR-UI-012 — Product list and default selection

- **Source**: `src/LendingDesk/Forms/LoanApplicationForm.cs:31-33`,
  `src/LendingDesk/Forms/PricingForm.cs:31-33`
- **Behaviour**: both screens use a `ComboBoxStyle.DropDownList` (no free text) with items
  in the order `TERM`, `LOC`, `EQUIP` and `SelectedIndex = 0`, so **TERM is the default**
  product on both screens and the product strings reaching the rules are always one of the
  three exact upper-case values (making [BR-PRC-007](#br-prc-007) unreachable from the UI).

<a name="br-ui-013"></a>
### BR-UI-013 — Launcher navigation, title and status bar

- **Source**: `src/LendingDesk/Forms/MainForm.cs:11-53`
- **Behaviour**: window title `"Contoso Commercial Lending Desk v3.8.2"`; header
  `"Contoso Bank — Commercial Lending Desk"` (em dash) bold 14 pt; sub-header
  `"Internal use only.  Direct issues to the Lending Systems team (x4471)."` (two spaces
  after the period) in `Color.DimGray`; four buttons in fixed order — New Loan Application,
  Pricing && Amortization, Borrower Lookup, Statements Export — each opening its form
  **modally** with `ShowDialog(this)` (one instance at a time, new instance per click, no
  state carried between screens).
- **Status bar quirk**: `"Connected: PROD (ORCL/lending)   |   User: " + Environment.UserName.ToUpperInvariant()`
  is **hard-coded** — it claims PROD and the `ORCL` service regardless of the actual
  connection string ([BR-CFG-001](#br-cfg-001)), which points at `FREEPDB1` in this repo.
- **No connection is opened at start-up**; database errors appear only when a screen acts.

<a name="br-ui-014"></a>
### BR-UI-014 — Blank deposit balance treated as zero

- **Source**: `src/LendingDesk/Forms/PricingForm.cs:85`
- **Behaviour**: `deposits = string.IsNullOrWhiteSpace(txtDeposits.Text) ? 0m : decimal.Parse(txtDeposits.Text)`
  — the only optional numeric field in the application; blank/whitespace means no
  relationship discount ([BR-PRC-004](#br-prc-004)). Every other field is mandatory
  (blank → `FormatException`).

<a name="br-ui-015"></a>
### BR-UI-015 — Culture-dependent parsing and formatting

- **Source**: all `decimal.Parse`/`int.Parse`/`ToString("C2")`/`ToString("0.000")` sites —
  `Forms/LoanApplicationForm.cs:74-80,145-147`, `Forms/PricingForm.cs:81-93,111`,
  `Forms/StatementsForm.cs:61,75`, `Data/OracleDb.cs:66,82`.
- **Behaviour**: no `IFormatProvider` is ever passed, so parsing and formatting follow the
  workstation's `CurrentCulture`: decimal separator, group separator, currency symbol and
  placement, and `ToShortDateString()` output all vary by machine. Under the production
  en-US configuration: `C2 → $1,234.50` / `-$25.00` / `$0.00`, `0.000 → 0.313`
  (away-from-zero at the midpoint, verified `0.4005 → 0.401`, `0.8885 → 0.889`),
  `0.00 → 7.25`. The migrated service layer must pin the culture explicitly to reproduce
  these strings.

---

## 9. Configuration (BR-CFG)

**No business threshold is configurable.** `src/LendingDesk/App.config` contains only the
three settings below; every rate, limit, fee and cap is a compile-time constant in
`Core/LoanCalculator.cs`, `Forms/LoanApplicationForm.cs` or `pkg_lending.sql`.

<a name="br-cfg-001"></a>
### BR-CFG-001 — Database target

- **Source**: `src/LendingDesk/App.config:4-6`, consumed by `Data/OracleDb.cs:10-18`.
- **Value**: connection string `LendingDb` =
  `User Id=lending;Password=lending_pw_2014;Data Source=localhost:1521/FREEPDB1`,
  provider `Oracle.ManagedDataAccess.Client` (package version 19.27.0,
  `src/LendingDesk/LendingDesk.csproj`). Credentials are stored in clear text and shared
  by all users (local demo credentials in this repository). A missing entry raises
  `InvalidOperationException` ([BR-SVC-003](#br-svc-003)).

<a name="br-cfg-002"></a>
### BR-CFG-002 — `Environment` app setting

- **Source**: `src/LendingDesk/App.config:9` (`Environment = PROD`).
- **Behaviour**: **never read** by any code path (no `AppSettings` access exists in the
  solution). The environment shown to users is the hard-coded status text of
  [BR-UI-013](#br-ui-013).

<a name="br-cfg-003"></a>
### BR-CFG-003 — `StatementExportPath` app setting

- **Source**: `src/LendingDesk/App.config:10` (`C:\LendingDesk\Exports`).
- **Behaviour**: **never read**; the CSV export writes to `Path.GetTempPath()`
  ([BR-UI-010](#br-ui-010)). Preserved as-is.

---

## 10. In-database declarative rules (BR-DAT)

Source of truth `database/schema.sql`, **verified against the live data dictionary**
(`USER_CONSTRAINTS`, `USER_CONS_COLUMNS`, `USER_TAB_COLUMNS`, `USER_TRIGGERS`,
`USER_SEQUENCES`, `USER_OBJECTS`, `USER_SOURCE`) after `docker compose up -d` +
`./database/setup-db.sh`; the deployed schema contains **nothing** beyond the repository
DDL (evidence in [`business-rules-sources.md`](business-rules-sources.md)).
System-generated constraint names (`SYS_C0086xx`) are assigned per install and must not be
depended upon.

<a name="br-dat-001"></a>
### BR-DAT-001 — `BORROWER`

`database/schema.sql:4-12`

| Column | Type | Rule |
|---|---|---|
| `BORROWER_ID` | `NUMBER(10,0)` | PRIMARY KEY (implies NOT NULL + unique index) |
| `LEGAL_NAME` | `VARCHAR2(200)` | NOT NULL |
| `TAX_ID` | `VARCHAR2(20)` | NOT NULL **and UNIQUE** (one borrower per tax id; no format check) |
| `CREDIT_SCORE` | `NUMBER(4,0)` | NOT NULL, **no range CHECK** (any integer up to 4 digits) |
| `DEPOSIT_BALANCE` | `NUMBER(14,2)` | NOT NULL **DEFAULT 0**, no non-negative CHECK |
| `YEARS_IN_BUSINESS` | `NUMBER(3,0)` | NOT NULL **DEFAULT 0**, no range CHECK |
| `CREATED_AT` | `DATE` | NOT NULL **DEFAULT SYSDATE** |

No `LEGAL_NAME` uniqueness; no soft-delete/status column.

<a name="br-dat-002"></a>
### BR-DAT-002 — `LOAN_APPLICATION`

`database/schema.sql:14-25`

| Column | Type | Rule |
|---|---|---|
| `APP_ID` | `NUMBER(10,0)` | PRIMARY KEY (populated from `SEQ_LOAN_APPLICATION`, [BR-ELG-010](#br-elg-010)) |
| `BORROWER_ID` | `NUMBER(10,0)` | NOT NULL, FK → `BORROWER(BORROWER_ID)` (no `ON DELETE` action ⇒ restrict) |
| `PRODUCT_TYPE` | `VARCHAR2(10)` | NOT NULL + **`CHECK (PRODUCT_TYPE IN ('TERM','LOC','EQUIP'))`** — the only value-domain CHECK in the schema (live condition verified verbatim) |
| `AMOUNT` | `NUMBER(14,2)` | NOT NULL; **no** min/max CHECK — [BR-ELG-001](#br-elg-001)/[BR-ELG-002](#br-elg-002) are app-side only |
| `TERM_MONTHS` | `NUMBER(4,0)` | NOT NULL; no range CHECK |
| `CREDIT_SCORE` | `NUMBER(4,0)` | NOT NULL; no range CHECK |
| `DTI` | `NUMBER(6,4)` | **nullable**; max magnitude 99.9999 ⇒ `ORA-01438` above that |
| `LTV` | `NUMBER(6,4)` | **nullable**; same precision limit |
| `STATUS` | `VARCHAR2(20)` | NOT NULL **DEFAULT 'SUBMITTED'**; **no CHECK** — the seed data alone uses `FUNDED`, `DECLINED`, `SUBMITTED` |
| `CREATED_AT` | `DATE` | NOT NULL **DEFAULT SYSDATE** |

<a name="br-dat-003"></a>
### BR-DAT-003 — `LOAN`

`database/schema.sql:27-38`

| Column | Type | Rule |
|---|---|---|
| `LOAN_ID` | `NUMBER(10,0)` | PRIMARY KEY (`SEQ_LOAN`) |
| `APP_ID` | `NUMBER(10,0)` | **nullable**, FK → `LOAN_APPLICATION(APP_ID)` — a loan may exist with no application |
| `BORROWER_ID` | `NUMBER(10,0)` | NOT NULL, FK → `BORROWER(BORROWER_ID)` |
| `PRODUCT_TYPE` | `VARCHAR2(10)` | NOT NULL, **no CHECK** — asymmetric with `LOAN_APPLICATION` ([§11](#11-duplicated--conflicting-thresholds)) |
| `PRINCIPAL` | `NUMBER(14,2)` | NOT NULL |
| `ANNUAL_RATE` | `NUMBER(6,3)` | NOT NULL — **3 decimals**, and no floor/ceiling CHECK, so the 4.00/12.50 clamp of [BR-PRC-005](#br-prc-005) is not enforced here |
| `TERM_MONTHS` | `NUMBER(4,0)` | NOT NULL |
| `ORIG_FEE` | `NUMBER(12,2)` | NOT NULL — never written by this application ([BR-PRC-006](#br-prc-006)) |
| `FUNDED_DATE` | `DATE` | NOT NULL — the accrual fallback anchor of [BR-SVC-002](#br-svc-002) |
| `STATUS` | `VARCHAR2(20)` | NOT NULL **DEFAULT 'ACTIVE'**, no CHECK; ignored by every rule, including the payoff quote |

<a name="br-dat-004"></a>
### BR-DAT-004 — `PAYMENT_SCHEDULE`

`database/schema.sql:40-49`

- Composite **PRIMARY KEY `PK_PAYMENT_SCHEDULE (LOAN_ID, PERIOD_NO)`** — the only
  explicitly named constraint (live name verified), so one row per loan-period.
- `LOAN_ID` NOT NULL, FK → `LOAN(LOAN_ID)`; `PERIOD_NO`, `DUE_DATE`, `PAYMENT_AMT`,
  `INTEREST_AMT`, `PRINCIPAL_AMT`, `BALANCE_AFTER` all NOT NULL.
- Scales: `PAYMENT_AMT`/`INTEREST_AMT`/`PRINCIPAL_AMT` `NUMBER(12,2)`,
  `BALANCE_AFTER` `NUMBER(14,2)` — 2 dp, matching the per-period rounding of
  [BR-AMT-002](#br-amt-002).
- **No** CHECK that `PAYMENT_AMT = INTEREST_AMT + PRINCIPAL_AMT`, that balances decrease,
  or that `BALANCE_AFTER >= 0` — [BR-SVC-002](#br-svc-002)'s `MIN(BALANCE_AFTER)` relies on
  those invariants being produced by the writer, not enforced.

<a name="br-dat-005"></a>
### BR-DAT-005 — `PAYMENT`

`database/schema.sql:51-59`

- `PAYMENT_ID` PRIMARY KEY (`SEQ_PAYMENT`); `LOAN_ID` NOT NULL, FK → `LOAN(LOAN_ID)`;
  `PERIOD_NO`, `PAID_DATE`, `AMOUNT` NOT NULL.
- `DAYS_LATE` `NUMBER(4,0)` NOT NULL **DEFAULT 0**; `LATE_FEE` `NUMBER(10,2)` NOT NULL
  **DEFAULT 0**.
- **No** FK from `(LOAN_ID, PERIOD_NO)` to `PAYMENT_SCHEDULE` and **no** uniqueness on that
  pair, so multiple (or orphan-period) payments per period are allowed; **no** CHECK tying
  `LATE_FEE` to [BR-SVC-001](#br-svc-001) or `DAYS_LATE` to `PAID_DATE − DUE_DATE`, and no
  paid/unpaid flag for fees (which is why [BR-SVC-002](#br-svc-002) sums them all).

<a name="br-dat-006"></a>
### BR-DAT-006 — Sequences

`database/schema.sql:61-63`; live values verified from `USER_SEQUENCES`.

| Sequence | START WITH | INCREMENT | MIN/MAX | CACHE | CYCLE | ORDER |
|---|---|---|---|---|---|---|
| `SEQ_LOAN_APPLICATION` | 1000 | 1 | 1 / 1.0E28 | 20 | NOCYCLE | NOORDER |
| `SEQ_LOAN` | 5000 | 1 | 1 / 1.0E28 | 20 | NOCYCLE | NOORDER |
| `SEQ_PAYMENT` | 90000 | 1 | 1 / 1.0E28 | 20 | NOCYCLE | NOORDER |

Only `SEQ_LOAN_APPLICATION` is used by the application ([BR-ELG-010](#br-elg-010)); the
seed data inserts explicit ids **below** the sequence starts for applications/loans and
`90001..90005` for payments, i.e. the seeded payment ids overlap the `SEQ_PAYMENT` range
and the first sequence-generated payment id would collide (`90000` is free, `90001` is not).
Cached, non-ordered sequences mean gaps are expected — ids are not a gapless audit trail.

<a name="br-dat-007"></a>
### BR-DAT-007 — Indexes

`database/schema.sql:65-67`: `IX_APP_BORROWER (LOAN_APPLICATION.BORROWER_ID)`,
`IX_LOAN_BORROWER (LOAN.BORROWER_ID)`, `IX_PAYMENT_LOAN (PAYMENT.LOAN_ID)`, all verified
`VALID`. No index on `PAYMENT_SCHEDULE.DUE_DATE` (the [BR-SVC-002](#br-svc-002) filter uses
the PK prefix plus a range scan on the whole loan's rows).

<a name="br-dat-008"></a>
### BR-DAT-008 — No triggers; `PKG_LENDING` is the only stored code

Verified on the live database: `USER_TRIGGERS` returns **no rows**; `USER_OBJECTS` contains
exactly 5 tables, 9 indexes, 3 sequences and `PKG_LENDING` (PACKAGE + PACKAGE BODY, both
`VALID`) — no views, no materialized views, no standalone procedures/functions, no jobs.
The deployed `PKG_LENDING` body from `USER_SOURCE` is **identical** (modulo whitespace) to
`database/plsql/pkg_lending.sql`, so no in-database rule exists outside this repository.

<a name="br-dat-009"></a>
### BR-DAT-009 — No database enforcement of eligibility or pricing thresholds

The only value-domain constraint in the entire schema is the `PRODUCT_TYPE` CHECK of
[BR-DAT-002](#br-dat-002). There is **no** CHECK, trigger or default enforcing the amount
minimum/maximum, term limits, credit-score floors, DTI or LTV caps, years-in-business rule,
rate floor/ceiling, fee minimums/caps, or late-fee bounds. Consequence for the migration:
the database cannot be used as a safety net or as a second source of truth for any
numeric rule — all of them live in application code (C#) or `PKG_LENDING`.

<a name="br-dat-010"></a>
### BR-DAT-010 — Seed schedule generator duplicates the amortization rules in PL/SQL

- **Source**: `database/seed/generate_schedules.sql:19-43`
- **Statement**: The `PAYMENT_SCHEDULE` rows that [BR-SVC-002](#br-svc-002) and
  [BR-UI-009](#br-ui-009) read are produced by a PL/SQL re-implementation of
  [BR-AMT-001](#br-amt-001)/[BR-AMT-002](#br-amt-002): same zero-rate branch
  (`IF v_i = 0 THEN ROUND(v_principal/v_term,2)`), same annuity formula with `POWER`,
  same per-period `ROUND(v_balance*v_i,2)`, same
  `IF p = v_term OR v_princ_part >= v_balance` drift absorption, same
  `EXIT WHEN v_balance <= 0`, and due dates `ADD_MONTHS(FUNDED_DATE, p)`.
- **Divergence risk (documented, not fixed)**: the PL/SQL version uses Oracle `NUMBER`
  arithmetic and `POWER` throughout, whereas C# routes `(1+i)^n` through IEEE `double`
  ([BR-AMT-001](#br-amt-001) step 4) — the two implementations can differ by a cent on long
  terms, and Oracle `ROUND` vs `MidpointRounding.AwayFromZero` agree only because both are
  half-away-from-zero.

---

## 11. Duplicated / conflicting thresholds

Every place the same number (or the same concept) is encoded twice. These are the highest
migration risk: a single modern rule must not silently unify two code paths.

| # | Threshold / concept | Location A | Location B | Relationship |
|---|---|---|---|---|
| 1 | Credit score 660 | [BR-ELG-004](#br-elg-004) LOC minimum, `Forms/LoanApplicationForm.cs:104` | [BR-PQL-001](#br-pql-001) top prequal band, `Forms/BorrowerLookupForm.cs:65` | **Duplicated constant, LEND-3987** — manual copy, agree today |
| 2 | Credit score 640 | [BR-ELG-004](#br-elg-004) default minimum (TERM), `:103` | [BR-PQL-001](#br-pql-001) second band, `:66` | Duplicated constant, LEND-3987 |
| 3 | Credit score 620 | [BR-ELG-004](#br-elg-004) EQUIP minimum, `:105` | [BR-PQL-001](#br-pql-001) third band, `:67` | Duplicated constant, LEND-3987 |
| 4 | Credit score 640 | [BR-ELG-004](#br-elg-004) TERM minimum | [BR-PRC-002](#br-prc-002) risk-spread band edge, `Core/LoanCalculator.cs:33` | **Same number, different purpose** (gate vs price); a policy change to one is not a change to the other |
| 5 | LTV 0.85 | [BR-ELG-007](#br-elg-007) EQUIP cap (`> 0.85` declines), `Forms/LoanApplicationForm.cs:129` | [BR-PRC-003](#br-prc-003) third band edge (`<= 0.85` ⇒ +0.40), `Core/LoanCalculator.cs:41` | Same number, **opposite strictness**: EQUIP at exactly 0.85 is eligible *and* priced at +0.40; TERM at 0.86–0.90 is eligible and priced at +0.90 |
| 6 | LTV meaning | [BR-ELG-007](#br-elg-007) computes `amount / collateral` | [BR-PRC-003](#br-prc-003) uses the **user-typed** "LTV (0-1)" field, `Forms/PricingForm.cs:84` | Same concept, **two different inputs** — the two screens can disagree |
| 7 | Rate used for the payment | [BR-ELG-005](#br-elg-005) est. payment at **base** rate, `Forms/LoanApplicationForm.cs:113` | [BR-UI-001](#br-ui-001) monthly payment at **priced** rate, `Forms/PricingForm.cs:89` | **Conflicting**: the approval panel's "Est. payment at base rate" is always ≤ the pricing screen's payment |
| 8 | Product term maxima | [BR-ELG-003](#br-elg-003) 120/84/36, `Forms/LoanApplicationForm.cs:95` | none in the database ([BR-DAT-002](#br-dat-002)) | App-only enforcement |
| 9 | Product domain `TERM/LOC/EQUIP` | `Forms/*.cs:32` combo items + `Core/LoanCalculator.cs:19-24,66-82` switches | `LOAN_APPLICATION.PRODUCT_TYPE` CHECK ([BR-DAT-002](#br-dat-002)); **absent** on `LOAN` ([BR-DAT-003](#br-dat-003)) | Encoded 4×; `LOAN` is unconstrained |
| 10 | Rate floor 4.00 / ceiling 12.50 | [BR-PRC-005](#br-prc-005), `Core/LoanCalculator.cs:13-14` | `LOAN.ANNUAL_RATE NUMBER(6,3)` — no CHECK ([BR-DAT-003](#br-dat-003)) | App-only; the DB also allows 3 dp while pricing yields 2 |
| 11 | Origination fee minimum 500 | TERM branch, `Core/LoanCalculator.cs:70` | EQUIP branch, `Core/LoanCalculator.cs:79` | Same constant duplicated in two branches (LOC uses 350) |
| 12 | Amortization algorithm | [BR-AMT-001](#br-amt-001)/[BR-AMT-002](#br-amt-002) in C# | [BR-DAT-010](#br-dat-010) PL/SQL replica in `database/seed/generate_schedules.sql:19-43` | **Duplicated implementation**, different `pow` numerics |
| 13 | Late-fee policy 10 / 5 % / 25 / 150 | [BR-SVC-001](#br-svc-001) PL/SQL only | `PAYMENT.LATE_FEE` has no CHECK ([BR-DAT-005](#br-dat-005)); no C# copy | Single source (good) — but the C# caller supplies the wrong input ([BR-UI-005](#br-ui-005)) |
| 14 | Validation message text | `Forms/LoanApplicationForm.cs:151` | `Forms/PricingForm.cs:99` | Identical literal `"One or more fields contain invalid numbers."` duplicated |
| 15 | DTI/LTV precision | displayed `0.000` (3 dp, away-from-zero) | persisted `Math.Round(x, 4)` (**ToEven**) into `NUMBER(6,4)` | Three different precisions/modes for one value (compared unrounded) |
| 16 | Environment / export path | `App.config` `Environment=PROD`, `StatementExportPath` ([BR-CFG-002](#br-cfg-002)/[BR-CFG-003](#br-cfg-003)) | hard-coded status text ([BR-UI-013](#br-ui-013)); `Path.GetTempPath()` ([BR-UI-010](#br-ui-010)) | **Conflicting**: config values are dead, code wins |

## 12. Preserved legacy bugs

Documented **as behaviour to reproduce**, per the migration mandate. None of these are
fixed in this repository.

| Ticket / id | Behaviour | Location |
|---|---|---|
| **LEND-5102** | The "Late Fee (DB)" button reads the **Loan Amount** text box as the payment amount, so the fee is almost always capped at `$150.00` | `Forms/PricingForm.cs:108` ([BR-UI-005](#br-ui-005)) |
| **LEND-3987** | Pre-qualification thresholds are a manual copy of the product credit-score minimums, kept in sync by hand | `Forms/BorrowerLookupForm.cs:62-68` ([BR-PQL-001](#br-pql-001)) |
| **LEND-4471** | Rounding/precision behaviour is frozen by Finance sign-off, including the VB6-era `(decimal)Math.Pow((double)(1+i), n)` round-trip through IEEE `double` | `Core/LoanCalculator.cs:8-10,94-96` ([BR-AMT-001](#br-amt-001)) |
| (no ticket) | Late fee returns the **$25 minimum for zero or negative payment amounts** (verified `(-500, 20) → 25`) | `plsql/pkg_lending.sql:32-33` ([BR-SVC-001](#br-svc-001)) |
| (no ticket) | Payoff quote of a fully amortized loan is **`0`** plus late fees, and ignores `LOAN.STATUS` and actual payment history (verified loan 4 → `0`) | `plsql/pkg_lending.sql:55-76` ([BR-SVC-002](#br-svc-002)) |
| (no ticket) | Payoff mixes `MIN(BALANCE_AFTER)` with `MAX(DUE_DATE)` from the same filtered set — correct only while balances decrease monotonically | `plsql/pkg_lending.sql:55-59` |
| (no ticket) | Payoff sums **all** `PAYMENT.LATE_FEE` rows although the comment says "unpaid late fees" — no paid/unpaid flag exists | `plsql/pkg_lending.sql:41-42,71-74` |
| (no ticket) | Payoff accrues interest from the last **scheduled** due date, not the last **paid** date, so delinquent loans under-accrue | `plsql/pkg_lending.sql:66` |
| (no ticket) | Unknown loan id raises unhandled `NO_DATA_FOUND` (`ORA-01403`) inside the package, surfacing as `"Payoff lookup failed: ..."` | `plsql/pkg_lending.sql:53` ([BR-UI-011](#br-ui-011)) |
| (no ticket) | Zero annual income raises `DivideByZeroException`, shown as `"Unexpected error: Attempted to divide by zero."` instead of a validation message | `Forms/LoanApplicationForm.cs:114,154-158` ([BR-ELG-005](#br-elg-005)) |
| (no ticket) | Borrower id is parsed **after** eligibility passes, so a non-numeric borrower id shows the *validation* box with no approval text and nothing saved | `Forms/LoanApplicationForm.cs:174` ([BR-ELG-011](#br-elg-011)) |
| (no ticket) | Approval panel text/colour is set **after** the insert, so a database failure leaves the previous result visible behind the error box | `Forms/LoanApplicationForm.cs:143-147` ([BR-ELG-009](#br-elg-009)) |
| (no ticket) | Persisted DTI/LTV use banker's rounding (`Math.Round(x, 4)` ⇒ `ToEven`) while every other rounding site is `AwayFromZero` | `Forms/LoanApplicationForm.cs:179-180` ([BR-ELG-010](#br-elg-010)) |
| (no ticket) | `PricingForm` catches only `FormatException`; a term of `0` (`ArgumentException`), an overflowing integer, or an unknown product crash the dialog | `Forms/PricingForm.cs:97-101` ([BR-UI-003](#br-ui-003)) |
| (no ticket) | `StatementsForm.btnLoad_Click` has no error handling at all — a blank/non-numeric loan id raises an unhandled `FormatException` | `Forms/StatementsForm.cs:45-51` ([BR-UI-009](#br-ui-009)) |
| (no ticket) | CSV export performs **no quoting/escaping** and writes `DBNull` as an empty field, so commas or culture-formatted values corrupt rows | `Forms/StatementsForm.cs:56-64` ([BR-UI-010](#br-ui-010)) |
| (no ticket) | CSV export ignores the configured `StatementExportPath` and writes to the OS temp directory, using the raw loan-id text in the file name | `Forms/StatementsForm.cs:65` ([BR-UI-010](#br-ui-010)/[BR-CFG-003](#br-cfg-003)) |
| (no ticket) | Borrower lookup swallows **all** exceptions and silently blanks the pre-qualification label | `Forms/BorrowerLookupForm.cs:72-75` ([BR-UI-008](#br-ui-008)) |
| (no ticket) | Tax-id search is case-sensitive while the term is upper-cased, so lower-case tax ids can never match; empty search returns all borrowers; user `%`/`_` act as wildcards | `Forms/BorrowerLookupForm.cs:43-51` ([BR-PQL-002](#br-pql-002)) |
| (no ticket) | `ACTIVE_LOANS` counts every `LOAN` row for the borrower regardless of `STATUS` | `Forms/BorrowerLookupForm.cs:47` ([BR-PQL-002](#br-pql-002)) |
| (no ticket) | Status bar hard-codes `Connected: PROD (ORCL/lending)` regardless of the actual connection string | `Forms/MainForm.cs:46` ([BR-UI-013](#br-ui-013)) |
| (no ticket) | Stored-function results are marshalled via `Convert.ToDecimal(ret.Value.ToString())` — a string round-trip that is culture-sensitive and cannot represent a `NULL` result | `Data/OracleDb.cs:66,82` ([BR-SVC-003](#br-svc-003)) |
| (no ticket) | Very small principals produce a `0.00` level payment, so the schedule holds the balance flat until the final period absorbs it (verified `0.02 @ 4 % × 12`) | `Core/LoanCalculator.cs:87-134` ([BR-AMT-002](#br-amt-002)) |
| (no ticket) | The `principalPortion >= balance` branch plus `balance <= 0` break can return **fewer rows than `termMonths`** (verified `100 @ 23 % × 120` → 119 rows) | `Core/LoanCalculator.cs:114-131` ([BR-AMT-002](#br-amt-002)) |
| (no ticket) | Seeded `PAYMENT` ids (`90001..90005`) collide with the `SEQ_PAYMENT` range (start 90000) | `database/seed/seed_data.sql:27-31`, `schema.sql:63` ([BR-DAT-006](#br-dat-006)) |
| (no ticket) | `App.config` credentials are clear-text and shared by all desk users | `App.config:5` ([BR-CFG-001](#br-cfg-001)) |

## 13. Eligibility rule evaluation order

Explicit and **observable**: `LoanApplicationForm.btnSubmit_Click` evaluates the gates in
source order and returns on the first failure, so exactly one decline reason is ever
displayed. When an application violates several rules, the **earliest** rule in this list
wins.

1. **Parse all inputs** ([BR-ELG-011](#br-elg-011)) — any parse failure aborts before any
   rule is evaluated (`Forms/LoanApplicationForm.cs:73-80`).
2. [BR-ELG-001](#br-elg-001) amount `< 25,000` (`:83`)
3. [BR-ELG-002](#br-elg-002) amount `> 5,000,000` (`:88`)
4. [BR-ELG-003](#br-elg-003) term outside `12 .. maxTerm(product)` (`:96`)
5. [BR-ELG-004](#br-elg-004) credit score `< minScore(product)` (`:106`)
6. [BR-ELG-005](#br-elg-005) DTI `> maxDti(product)` (`:116`) — computes `estPayment`
   ([BR-AMT-001](#br-amt-001) at the base rate) and can raise `DivideByZeroException` here
7. [BR-ELG-006](#br-elg-006) collateral `<= 0` (`:123`)
8. [BR-ELG-007](#br-elg-007) LTV `> maxLtv(product)` (`:130`)
9. [BR-ELG-008](#br-elg-008) product `LOC` and years in business `< 2` (`:137`)
10. **Persist** ([BR-ELG-010](#br-elg-010), `:143`) — the borrower id is parsed here and a
    database error aborts before the approval panel is updated
11. **Approve** ([BR-ELG-009](#br-elg-009), `:144-147`)

Worked example (all rules violated at once): amount `1,000`, term `6`, score `500`,
income `0`, collateral `0`, LOC, 0 years ⇒ the panel shows only
`DECLINED\nLoan amount below $25,000 minimum.`

Order within the other families:
- Pricing ([BR-PRC-005](#br-prc-005)): sum → floor → ceiling → round (a sum below the floor
  and above the ceiling is impossible, so the two clamps never interact).
- Origination fee ([BR-PRC-006](#br-prc-006)): round → minimum → cap (TERM only).
- Late fee ([BR-SVC-001](#br-svc-001)): grace → percentage+round → minimum → cap.
- Payoff ([BR-SVC-002](#br-svc-002)): rate lookup → schedule aggregate → fallback →
  accrual → accrual floor → late-fee sum → final round.
- Amortization ([BR-AMT-002](#br-amt-002)): payment (once) → per-period interest round →
  final/early absorption → balance update → row rounding → `balance <= 0` break.
- Band rules ([BR-PRC-002](#br-prc-002), [BR-PRC-003](#br-prc-003),
  [BR-PRC-004](#br-prc-004), [BR-PQL-001](#br-pql-001)): top-down, first match wins.

## 14. Rules that could not be classified

None. Every executable statement in `src/LendingDesk/**`, `database/schema.sql`,
`database/plsql/pkg_lending.sql`, `database/seed/**` and `src/LendingDesk/App.config` is
either assigned a rule ID above or is pure presentation scaffolding (control construction,
sizes, locations, fonts, `AddRow` layout helpers at
`Forms/LoanApplicationForm.cs:57-65` and `Forms/PricingForm.cs:66-74`, and
`Program.cs:9-15` application bootstrap). Two judgement calls worth flagging for review:

- `tools/ParityCorpusGenerator/**` is a test-fixture generator, not a business rule; its
  boundary matrices were used as cross-checks but are not catalogued as rules.
- `database/seed/**` is demo data, not policy; the one seed artefact with rule content is
  the amortization replica catalogued as [BR-DAT-010](#br-dat-010).
