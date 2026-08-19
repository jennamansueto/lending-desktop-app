# Business-Rule Catalog — sweep coverage and verification evidence

Companion to [`business-rules.md`](business-rules.md). It records **what was inspected**,
**what was executed**, and **the raw outputs** the boundary/rounding claims rest on, so the
catalog can be re-derived deterministically.

## 1. Sources swept (100 % of executable content)

| Source | Lines | Coverage |
|---|---|---|
| `src/LendingDesk/Core/LoanCalculator.cs` | 145 | every method: `GetBaseRate`, `GetRiskSpread`, `GetLtvAdjustment`, `GetRelationshipDiscount`, `PriceRate`, `CalcOriginationFee`, `MonthlyPayment`, `BuildSchedule`, `AmortizationRow` |
| `src/LendingDesk/Data/OracleDb.cs` | 86 | every method: `ConnectionString`, `Open`, `Query`, `Execute`, `CalcLateFee`, `GetPayoffAmount` |
| `src/LendingDesk/Forms/LoanApplicationForm.cs` | 183 | ctor, `AddRow`, `btnSubmit_Click`, `Reject`, `SaveApplication` |
| `src/LendingDesk/Forms/PricingForm.cs` | 120 | ctor, `AddRow`, `btnPrice_Click`, `btnLateFee_Click` |
| `src/LendingDesk/Forms/BorrowerLookupForm.cs` | 78 | ctor, `btnSearch_Click`, `grid_SelectionChanged` |
| `src/LendingDesk/Forms/StatementsForm.cs` | 84 | ctor, `btnLoad_Click`, `btnExport_Click`, `btnPayoff_Click` |
| `src/LendingDesk/Forms/MainForm.cs` | 66 | ctor, `MakeButton`, four navigation lambdas |
| `src/LendingDesk/Program.cs` | 17 | bootstrap only (no rules) |
| `src/LendingDesk/App.config` | 12 | all three settings |
| `database/schema.sql` | 67 | 5 tables, all columns/constraints/defaults, 3 sequences, 3 indexes |
| `database/plsql/pkg_lending.sql` | 80 | both functions, line by line |
| `database/seed/seed_data.sql`, `database/seed/generate_schedules.sql` | 33 / 51 | demo data + the PL/SQL amortization replica (BR-DAT-010) |
| `tools/ParityCorpusGenerator/Program.cs` | — | read as a cross-check of boundary matrices; not a rule source |

### Event wire-up sweep

`grep -n '+=' src/LendingDesk/Forms/*.cs` returns 13 hits. 11 are event wire-ups, all
followed end to end; 2 are layout arithmetic:

| Hit | Kind | Rule |
|---|---|---|
| `MainForm.cs:33,36,39,42` | `Click` lambdas | BR-UI-013 |
| `LoanApplicationForm.cs:46` | `btnSubmit.Click` | BR-ELG-001..011, BR-UI-006/007 |
| `LoanApplicationForm.cs:64` | `y += 34` (layout) | n/a |
| `PricingForm.cs:42` | `btnPrice.Click` | BR-PRC-001..007, BR-AMT-001/002, BR-UI-001/002/003/014 |
| `PricingForm.cs:54` | `btnLate.Click` | BR-SVC-001/003, BR-UI-004/005 |
| `PricingForm.cs:73` | `y += 32` (layout) | n/a |
| `BorrowerLookupForm.cs:25` | `btnSearch.Click` | BR-PQL-002 |
| `BorrowerLookupForm.cs:32` | `grid.SelectionChanged` | BR-PQL-001, BR-UI-008 |
| `StatementsForm.cs:27` | `btnLoad.Click` | BR-UI-009 |
| `StatementsForm.cs:29` | `btnExport.Click` | BR-UI-010 |
| `StatementsForm.cs:31` | `btnPayoff.Click` | BR-SVC-002/004, BR-UI-011 |

### Embedded SQL sweep

Four SQL statements are embedded in C#, plus two stored-function calls:

| Location | Statement | Rule |
|---|---|---|
| `Forms/LoanApplicationForm.cs:169-173` | `INSERT INTO LOAN_APPLICATION ... SEQ_LOAN_APPLICATION.NEXTVAL ... 'SUBMITTED', SYSDATE` | BR-ELG-010 |
| `Forms/BorrowerLookupForm.cs:44-51` | borrower search + `ACTIVE_LOANS` scalar subquery | BR-PQL-002 |
| `Forms/StatementsForm.cs:47-50` | `SELECT ... FROM PAYMENT_SCHEDULE WHERE LOAN_ID = :id ORDER BY PERIOD_NO` | BR-UI-009 |
| `Data/OracleDb.cs:58` | `PKG_LENDING.CALC_LATE_FEE` (stored function) | BR-SVC-001/003 |
| `Data/OracleDb.cs:74` | `PKG_LENDING.GET_PAYOFF_AMOUNT` (stored function) | BR-SVC-002/003 |

No other SQL exists in the solution (`Query`/`Execute` are only called from the three call
sites above).

## 2. Environment used for verification

```bash
docker compose up -d                 # gvenzl/oracle-free:23-slim -> localhost:1521/FREEPDB1
./database/setup-db.sh               # schema + PKG_LENDING + seed data (lending/lending_pw_2014)
dotnet build Contoso.Lending.Desktop.sln   # net472 via reference assemblies -> Build succeeded, 0 warnings
```

C# rule behaviour was exercised by compiling **the unmodified**
`src/LendingDesk/Core/LoanCalculator.cs` into a throwaway console project outside the
repository (`/tmp/rulecheck`, net8.0, `<Compile Include="…/LoanCalculator.cs" />`) and
printing boundary values. No repository file was modified for verification, and no
verification harness was committed.

The WinForms UI was **not** run under mono/Xvfb: every UI rule in the catalog is a literal
string, format specifier, colour or control property read directly from the source, and the
golden screenshots in `docs/golden/` corroborate the layout. This is the one deliberate gap
in dynamic verification.

## 3. Live database verification

Queried after setup: `USER_CONSTRAINTS` (46 rows), `USER_CONS_COLUMNS` (47 rows),
`USER_TAB_COLUMNS` (41 rows), `USER_TRIGGERS` (**0 rows**), `USER_SEQUENCES` (3 rows),
`USER_OBJECTS` (19 rows), `USER_SOURCE` (`PKG_LENDING` body).

Findings:

- **Constraints** — every NOT NULL, PK, UNIQUE and FK in `schema.sql` is present, `ENABLED`,
  `NOT DEFERRABLE`, `VALIDATED`. The **only** value-domain CHECK in the schema is
  `LOAN_APPLICATION`: `PRODUCT_TYPE IN ('TERM','LOC','EQUIP')` (BR-DAT-002/009).
  `PK_PAYMENT_SCHEDULE (LOAN_ID, PERIOD_NO)` is the only explicitly named constraint; all
  others are `SYS_C0086xx` (install-specific names).
- **Defaults** — `BORROWER.DEPOSIT_BALANCE 0`, `BORROWER.YEARS_IN_BUSINESS 0`,
  `BORROWER.CREATED_AT SYSDATE`, `LOAN_APPLICATION.STATUS 'SUBMITTED'`,
  `LOAN_APPLICATION.CREATED_AT SYSDATE`, `LOAN.STATUS 'ACTIVE'`, `PAYMENT.DAYS_LATE 0`,
  `PAYMENT.LATE_FEE 0`. Nullable columns: `LOAN.APP_ID`, `LOAN_APPLICATION.DTI`,
  `LOAN_APPLICATION.LTV` (everything else NOT NULL).
- **Triggers** — none. **Objects** — 5 tables, 9 indexes, 3 sequences,
  `PKG_LENDING` PACKAGE + PACKAGE BODY (both `VALID`); no views, standalone
  procedures/functions or jobs.
- **Sequences** — `SEQ_LOAN_APPLICATION` `LAST_NUMBER 1000`, `SEQ_LOAN` `5000`,
  `SEQ_PAYMENT` `90000`; `INCREMENT_BY 1`, `CACHE 20`, `NOCYCLE`, `NOORDER`.
- **Stored code parity** — the deployed `PKG_LENDING` body from `USER_SOURCE` is identical
  (whitespace-normalized) to `database/plsql/pkg_lending.sql`; nothing exists only in the
  deployed database.

### Executed PL/SQL results

`ROUND` semantics: `ROUND(2.005,2) = 2.01`, `ROUND(-2.005,2) = -2.01`, `ROUND(0.125,2) = 0.13`,
`ROUND(0.135,2) = 0.14` → half-away-from-zero (BR-SVC-001/002).

`PKG_LENDING.CALC_LATE_FEE(payment, days)`:

| payment | days | result | shows |
|---|---|---|---|
| 500 | 10 | `0` | grace inclusive at 10 |
| 500 | 11 | `25` | day 11 chargeable; 5 % = 25 hits the minimum exactly |
| 400 | 11 | `25` | minimum lifts 20 → 25 |
| 500.10 | 11 | `25.01` | above the minimum, 2 dp |
| 1000.05 | 20 | `50` | `50.0025` rounds to `50.00` |
| 3000 | 11 | `150` | cap |
| 3000.20 | 11 | `150` | cap strict `>` |
| 500 | 0 | `0` | zero days → grace |
| 500 | -5 | `0` | negative days → grace |
| **-500** | 20 | **`25`** | negative payment still charged the minimum (preserved bug) |

`PKG_LENDING.GET_PAYOFF_AMOUNT(loan, SYSDATE)` on the seeded data (2026-08-19):
loan 1 `135188.49`, loan 2 `21104.79` (includes the seeded `150.00` late fee),
loan 3 `400409.76`, **loan 4 `0`** (fully amortized LOC — preserved bug),
loan 5 `83100.87`. `GET_PAYOFF_AMOUNT(1, DATE '2021-04-01')` → `450000` (fallback to
`PRINCIPAL`/`FUNDED_DATE` plus the accrual floor).

## 4. Executed C# results (LoanCalculator)

Risk spread (BR-PRC-002): 300→2.75, 619→2.75, 639→2.75, **640→1.60**, 679→1.60,
**680→0.85**, 719→0.85, **720→0.35**, 759→0.35, **760→0.00**, 850→0.00.

LTV adjustment (BR-PRC-003): 0→-0.15, **0.60→-0.15**, 0.6001→0.00, **0.75→0.00**,
0.7501→0.40, **0.85→0.40**, 0.8501→0.90, 1.5→0.90.

Relationship discount (BR-PRC-004): 0→0.00, 99999.99→0.00, **100000→0.10**,
249999.99→0.10, **250000→0.25**.

Priced rate (BR-PRC-005): `TERM/800/0.50/250000 → 6.10` (minimum reachable);
`LOC/600/1.00/0 → 10.90` (maximum reachable); `EQUIP/600/1.00/0 → 10.55`;
`TERM/760/0.50/250000 → 6.10`. Neither the 4.00 floor nor the 12.50 ceiling is reachable
with today's tables.

Origination fee (BR-PRC-006): TERM 25000→500, 2500000→25000 (cap), 5000000→25000;
LOC 25000→350, 46666.67→350.00, 2500000→18750.00, 5000000→37500.00 (no cap);
EQUIP 25000→500, 46666.67→583.33, 5000000→62500.00 (no cap).

Monthly payment (BR-AMT-001): `250000 @7.25 ×36 → 7747.88`; `450000 @7.25 ×84 → 6846.83`;
`25000 @6.50 ×12 → 2157.41`; `100000 @0 ×12 → 8333.33`; `100000 @0 ×7 → 14285.71`.
`i` for 7.25 % = `0.0060416666666666666666666667`; `(decimal)Math.Pow((double)(1+i), 84)` =
`1.65859867491189` (the `double` round-trip keeps ~15 significant digits).

Schedule (BR-AMT-002), `450000 @7.25 ×84`: 84 rows; p1 `pay 6846.83 / int 2718.75 /
prin 4128.08 / bal 445871.92`; p84 `pay 6847.19 / int 41.12 / prin 6806.07 / bal 0.00`.
`1000 @0 ×3` → `333.33, 333.33, 333.34`. `0.02 @4 ×12` → payment rounds to `0.00` and the
balance stays at `0.02` for 11 periods before the final period absorbs it.
**Early termination**: `100 @23.00 ×120` → **119 rows** (`principalPortion >= balance` fires
in period 119, then `balance <= 0` breaks the loop) — the only case found in a sweep of
term 12..120 × rate 0.50..25.00 × principal 100/300/900/…/200000.

Exceptions: `MonthlyPayment(1000, 5, 0)` → `ArgumentException: termMonths must be positive`;
`GetBaseRate("XYZ")` and `CalcOriginationFee(1000, "XYZ")` →
`ArgumentException: Unknown product type: XYZ`.

Formatting/rounding (BR-UI-015): en-US `C2`: `1234.5 → $1,234.50`, `-25 → -$25.00`,
`0 → $0.00`; `"0.000"`: `0.3125 → 0.313`, `0.4005 → 0.401`, `0.8885 → 0.889`
(away-from-zero at the midpoint); `"0.00"`: `7.25 → 7.25`.
`(600m)/(0m/12m)` → `DivideByZeroException` (BR-ELG-005 with zero annual income).
`Math.Round(0.400006m, 4) → 0.4000` (banker's rounding on the persistence path,
BR-ELG-010).

## 5. Known gaps

1. The WinForms UI was not driven interactively (see §2); UI rules are source-derived.
2. `NULL` arguments to `PKG_LENDING.CALC_LATE_FEE` return `NULL`; the resulting client-side
   failure mode was reasoned about, not executed, because the UI cannot produce it.
3. Constraint names beginning `SYS_C` are install-specific; the catalog references the
   column-level rule, not the generated name.
