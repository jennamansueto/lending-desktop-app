# Legacy data profile — Oracle `LENDING` schema

Pre-migration profile of the system of record for the Contoso Commercial Lending Desk.
This document is **descriptive only**: it records the schema and data exactly as they
exist today, including quirks. Nothing here is a recommendation to change legacy
behaviour.

* Source of truth: `database/schema.sql`, `database/plsql/pkg_lending.sql`,
  `database/seed/seed_data.sql`, `database/seed/generate_schedules.sql`.
* Profiled instance: `gvenzl/oracle-free:23-slim` container from `docker-compose.yml`
  (`docker compose up -d && ./database/setup-db.sh`), reported version
  `Oracle AI Database 26ai Free Release 23.26.2.0.0`, database character set
  `AL32UTF8`, session NLS `NLS_NUMERIC_CHARACTERS='.,'`, `NLS_SORT=BINARY`,
  `NLS_COMP=BINARY`.
* Machine-readable parity companion: `database/checks/` (row counts, exact numeric
  sums, per-row SHA-256 hash chains, and the committed Oracle baseline).
* All figures below were produced by querying the seeded database, not by reading
  the seed scripts.

Tables profiled: `BORROWER`, `LOAN_APPLICATION`, `LOAN`, `PAYMENT_SCHEDULE`,
`PAYMENT` (the complete set of tables in the schema; the schema also contains
3 sequences, 3 explicit indexes and the `PKG_LENDING` package).

Row counts (`SELECT COUNT(*)`):

| Table | Rows |
|---|---|
| `BORROWER` | 8 |
| `LOAN_APPLICATION` | 7 |
| `LOAN` | 5 |
| `PAYMENT_SCHEDULE` | 372 |
| `PAYMENT` | 5 |

---

## 1. Type-mapping conventions used throughout

These conventions are applied per column in the tables below; the per-column
"Postgres" column names the concrete recommendation.

| Oracle | Recommended Postgres | Notes |
|---|---|---|
| `NUMBER(p,0)` used as a surrogate key | `numeric(p)` (exact carry-over) or `integer`/`bigint` if the service layer is allowed to narrow | `numeric(p)` is the only mapping that preserves the legacy value domain byte-for-byte. Narrowing to `integer` is safe for the *current* domains (`NUMBER(10)` max 9 999 999 999 exceeds `int4`; `bigint` is required if the legacy domain is to be preserved). |
| `NUMBER(p,0)` small-scale attribute (`CREDIT_SCORE`, `TERM_MONTHS`, `YEARS_IN_BUSINESS`, `DAYS_LATE`, `PERIOD_NO`) | `numeric(p)` (or `smallint`/`integer`) | `numeric(p)` keeps the "at most p digits" rule; narrowing to `smallint` changes the rejected-value boundary. |
| `NUMBER(p,s)`, `s > 0` (money, rates, ratios) | **`numeric(p,s)` — identical `p`/`s`** | Mandatory. `double precision`/`real` would break both the money arithmetic and the checksum baseline. |
| `DATE` | `timestamp(0)` (recommended) or `date` | Oracle `DATE` always carries a time component with 1-second resolution. Every date value in the seeded database is exactly midnight (verified: 0 rows with `col <> TRUNC(col)` in all five tables), so `date` is behaviourally equivalent **for today's data** — but the legacy default `SYSDATE` writes a real time-of-day, so `timestamp(0)` is the faithful mapping. |
| `VARCHAR2(n)` (byte semantics, `NLS_LENGTH_SEMANTICS=BYTE`) | `varchar(n)` | Keep the length limit as a rule (it is an implicit validation). `text` drops that rule. `varchar(n)` in Postgres counts *characters*, Oracle here counts *bytes* — identical for ASCII data (all current data is ASCII), divergent for multi-byte input. |
| Sequence (`START WITH`, `INCREMENT BY 1`, `NOCYCLE`, `CACHE 20`) | `CREATE SEQUENCE ... START WITH ... INCREMENT BY 1 NO CYCLE CACHE 20` | Do not convert to `GENERATED ... AS IDENTITY` unless the service layer stops supplying keys explicitly: today the client always supplies the key (see §8, hazard H-01). |

Global note on `NUMBER` without precision: none of the five tables uses an
unconstrained `NUMBER`. All PL/SQL locals in `PKG_LENDING` do (`v_fee NUMBER`,
`v_balance NUMBER`, …); that is a code-level concern, not a column mapping.

---

## 2. `BORROWER`

**Primary key:** `BORROWER_ID` (system-named constraint `SYS_C008649`, unique index of the same name).
**Unique:** `TAX_ID` (`SYS_C008650`, unique index of the same name).
**Foreign keys:** none (this is the root entity).
**CHECK constraints:** only the 6 auto-generated `NOT NULL` checks
(`LEGAL_NAME`, `TAX_ID`, `CREDIT_SCORE`, `DEPOSIT_BALANCE`, `YEARS_IN_BUSINESS`, `CREATED_AT`).
**Indexes:** `SYS_C008649` (unique, `BORROWER_ID`), `SYS_C008650` (unique, `TAX_ID`).
**Sequence:** none — `BORROWER_ID` is supplied by the caller.

| # | Column | Oracle type | Null? | Default | Postgres recommendation |
|---|---|---|---|---|---|
| 1 | `BORROWER_ID` | `NUMBER(10,0)` | NOT NULL (PK) | — | `numeric(10)` PK |
| 2 | `LEGAL_NAME` | `VARCHAR2(200 BYTE)` | NOT NULL | — | `varchar(200)` |
| 3 | `TAX_ID` | `VARCHAR2(20 BYTE)` | NOT NULL, UNIQUE | — | `varchar(20)` UNIQUE |
| 4 | `CREDIT_SCORE` | `NUMBER(4,0)` | NOT NULL | — | `numeric(4)` |
| 5 | `DEPOSIT_BALANCE` | `NUMBER(14,2)` | NOT NULL | `0` | `numeric(14,2)` DEFAULT 0 |
| 6 | `YEARS_IN_BUSINESS` | `NUMBER(3,0)` | NOT NULL | `0` | `numeric(3)` DEFAULT 0 |
| 7 | `CREATED_AT` | `DATE` | NOT NULL | `SYSDATE` | `timestamp(0)` DEFAULT `localtimestamp(0)` |

### Numeric aggregates

| Column | SUM | MIN | MAX |
|---|---|---|---|
| `BORROWER_ID` | 36 | 1 | 8 |
| `CREDIT_SCORE` | 5591 | 631 | 778 |
| `DEPOSIT_BALANCE` | 1225000.00 | 12000.00 | 505000.00 |
| `YEARS_IN_BUSINESS` | 74 | 3 | 18 |

### Date aggregates

| Column | MIN | MAX |
|---|---|---|
| `CREATED_AT` | 2008-02-25 00:00:00 | 2020-09-17 00:00:00 |

### Text profile

| Column | Distinct | Min length | Max length | Lexical MIN / MAX |
|---|---|---|---|---|
| `LEGAL_NAME` | 8 | 22 | 27 | `ACME INDUSTRIAL SUPPLY LLC` / `HARBORLIGHT MARINE SERVICES` |
| `TAX_ID` | 8 | 10 | 10 | `84-1234567` / `84-8901234` |

`TAX_ID` is stored as a formatted string (`NN-NNNNNNN`), not digits — the format is
not enforced by any constraint.

### Semantic hazards

* `CREDIT_SCORE NUMBER(4)` permits 0–9999 with no `CHECK`; FICO-range validation
  lives only in the application (BR-ELG-004 / BR-PQL-001). Do not add a constraint
  during migration — it would reject data the legacy system accepts.
* `DEPOSIT_BALANCE` drives the relationship discount (BR-PRC-004); a
  `double precision` mapping would perturb pricing.
* `CREATED_AT DEFAULT SYSDATE` is server-clock, session-timezone-free
  (`DATE` has no timezone). `now()`/`current_timestamp` in Postgres is
  `timestamptz`-derived and transaction-scoped; `localtimestamp(0)` is the closest
  match (`SYSDATE` is statement/server-clock based, so this remains an approximation).

---

## 3. `LOAN_APPLICATION`

**Primary key:** `APP_ID` (`SYS_C008659`).
**Foreign keys:** `BORROWER_ID` → `BORROWER(BORROWER_ID)` (`SYS_C008660`, `NO ACTION`, `NOT DEFERRABLE`, `VALIDATED`).
**Unique constraints:** none beyond the PK.
**CHECK constraints:** `SYS_C008658`: `PRODUCT_TYPE IN ('TERM','LOC','EQUIP')`, plus 7 auto-generated `NOT NULL` checks (`BORROWER_ID`, `PRODUCT_TYPE`, `AMOUNT`, `TERM_MONTHS`, `CREDIT_SCORE`, `STATUS`, `CREATED_AT`).
**Indexes:** `SYS_C008659` (unique, `APP_ID`), `IX_APP_BORROWER` (non-unique, `BORROWER_ID`).
**Sequence:** `SEQ_LOAN_APPLICATION` (`START WITH 1000`, `INCREMENT BY 1`, `NOCYCLE`, `NOORDER`, `CACHE 20`, `LAST_NUMBER` = 1000, i.e. never drawn from in the seeded database).

| # | Column | Oracle type | Null? | Default | Postgres recommendation |
|---|---|---|---|---|---|
| 1 | `APP_ID` | `NUMBER(10,0)` | NOT NULL (PK) | — | `numeric(10)` PK |
| 2 | `BORROWER_ID` | `NUMBER(10,0)` | NOT NULL, FK | — | `numeric(10)` FK |
| 3 | `PRODUCT_TYPE` | `VARCHAR2(10 BYTE)` | NOT NULL, CHECK | — | `varchar(10)` + identical `CHECK` |
| 4 | `AMOUNT` | `NUMBER(14,2)` | NOT NULL | — | `numeric(14,2)` |
| 5 | `TERM_MONTHS` | `NUMBER(4,0)` | NOT NULL | — | `numeric(4)` |
| 6 | `CREDIT_SCORE` | `NUMBER(4,0)` | NOT NULL | — | `numeric(4)` |
| 7 | `DTI` | `NUMBER(6,4)` | **NULL allowed** | — | `numeric(6,4)` |
| 8 | `LTV` | `NUMBER(6,4)` | **NULL allowed** | — | `numeric(6,4)` |
| 9 | `STATUS` | `VARCHAR2(20 BYTE)` | NOT NULL | `'SUBMITTED'` | `varchar(20)` DEFAULT `'SUBMITTED'`, **no** CHECK |
| 10 | `CREATED_AT` | `DATE` | NOT NULL | `SYSDATE` | `timestamp(0)` DEFAULT `localtimestamp(0)` |

### Numeric aggregates

| Column | SUM | MIN | MAX | NULLs |
|---|---|---|---|---|
| `APP_ID` | 28 | 1 | 7 | 0 |
| `BORROWER_ID` | 30 | 1 | 8 | 0 |
| `AMOUNT` | 2240000.00 | 95000.00 | 820000.00 | 0 |
| `TERM_MONTHS` | 480 | 36 | 120 | 0 |
| `CREDIT_SCORE` | 4960 | 655 | 778 | 0 |
| `DTI` | 2.4140 | 0.2210 | 0.4380 | 0 |
| `LTV` | 5.2200 | 0.5500 | 0.8800 | 0 |

### Date aggregates

| Column | MIN | MAX |
|---|---|---|
| `CREATED_AT` | 2020-08-03 00:00:00 | 2024-01-22 00:00:00 |

### Low-cardinality distributions

| `PRODUCT_TYPE` | Rows |
|---|---|
| `EQUIP` | 2 |
| `LOC` | 1 |
| `TERM` | 4 |

| `STATUS` | Rows |
|---|---|
| `DECLINED` | 1 |
| `FUNDED` | 5 |
| `SUBMITTED` | 1 |

| `TERM_MONTHS` | Rows |
|---|---|
| 36 | 1 |
| 48 | 1 |
| 60 | 2 |
| 72 | 1 |
| 84 | 1 |
| 120 | 1 |

| `PRODUCT_TYPE` × `STATUS` | Rows |
|---|---|
| `EQUIP` / `FUNDED` | 2 |
| `LOC` / `FUNDED` | 1 |
| `TERM` / `DECLINED` | 1 |
| `TERM` / `FUNDED` | 2 |
| `TERM` / `SUBMITTED` | 1 |

### Semantic hazards

* `DTI`/`LTV` are `NUMBER(6,4)`: they hold ratios (`0.3120`), **not** percentages, and
  the precision permits values up to `99.9999`. The UI formats them as `"0.000"`
  (BR-UI-001 family) — i.e. the display truncates the stored 4th decimal. Preserve
  4 stored decimals; the checksum baseline formats them with exactly 4 decimals.
* `DTI`/`LTV` nullable while the eligibility rules (BR-ELG-005 / BR-ELG-007) always
  compute a value: a NULL means "row written by something other than the eligibility
  path". Keep them nullable.
* `STATUS` has a default but **no** `CHECK`. Observed values are
  `SUBMITTED`/`FUNDED`/`DECLINED`, and the application writes those, but the database
  accepts any 20-byte string. Do not add an enum or a `CHECK`: that would tighten a
  rule the legacy system does not enforce.
* Two applications have no `LOAN` row (`APP_ID` 6 `DECLINED`, `APP_ID` 7 `SUBMITTED`);
  one borrower (`BORROWER_ID` 6) has no application. Any migration verifier must not
  assume 1:1 coverage.

---

## 4. `LOAN`

**Primary key:** `LOAN_ID` (`SYS_C008669`).
**Foreign keys:** `APP_ID` → `LOAN_APPLICATION(APP_ID)` (`SYS_C008670`, `NO ACTION`); `BORROWER_ID` → `BORROWER(BORROWER_ID)` (`SYS_C008671`, `NO ACTION`).
**Unique constraints:** none beyond the PK — in particular `APP_ID` is **not** unique.
**CHECK constraints:** 8 auto-generated `NOT NULL` checks (`BORROWER_ID`, `PRODUCT_TYPE`, `PRINCIPAL`, `ANNUAL_RATE`, `TERM_MONTHS`, `ORIG_FEE`, `FUNDED_DATE`, `STATUS`). **No** `PRODUCT_TYPE` value check here (asymmetric with `LOAN_APPLICATION`).
**Indexes:** `SYS_C008669` (unique, `LOAN_ID`), `IX_LOAN_BORROWER` (non-unique, `BORROWER_ID`).
**Sequence:** `SEQ_LOAN` (`START WITH 5000`, `INCREMENT BY 1`, `NOCYCLE`, `NOORDER`, `CACHE 20`, `LAST_NUMBER` = 5000, never drawn from).

| # | Column | Oracle type | Null? | Default | Postgres recommendation |
|---|---|---|---|---|---|
| 1 | `LOAN_ID` | `NUMBER(10,0)` | NOT NULL (PK) | — | `numeric(10)` PK |
| 2 | `APP_ID` | `NUMBER(10,0)` | **NULL allowed**, FK | — | `numeric(10)` FK, nullable, **not** unique |
| 3 | `BORROWER_ID` | `NUMBER(10,0)` | NOT NULL, FK | — | `numeric(10)` FK |
| 4 | `PRODUCT_TYPE` | `VARCHAR2(10 BYTE)` | NOT NULL | — | `varchar(10)`, **no** CHECK |
| 5 | `PRINCIPAL` | `NUMBER(14,2)` | NOT NULL | — | `numeric(14,2)` |
| 6 | `ANNUAL_RATE` | `NUMBER(6,3)` | NOT NULL | — | `numeric(6,3)` |
| 7 | `TERM_MONTHS` | `NUMBER(4,0)` | NOT NULL | — | `numeric(4)` |
| 8 | `ORIG_FEE` | `NUMBER(12,2)` | NOT NULL | — | `numeric(12,2)` |
| 9 | `FUNDED_DATE` | `DATE` | NOT NULL | — | `timestamp(0)` |
| 10 | `STATUS` | `VARCHAR2(20 BYTE)` | NOT NULL | `'ACTIVE'` | `varchar(20)` DEFAULT `'ACTIVE'`, **no** CHECK |

### Numeric aggregates

| Column | SUM | MIN | MAX | NULLs |
|---|---|---|---|---|
| `LOAN_ID` | 15 | 1 | 5 | 0 |
| `APP_ID` | 15 | 1 | 5 | 0 |
| `BORROWER_ID` | 18 | 1 | 7 | 0 |
| `PRINCIPAL` | 2005000.00 | 175000.00 | 820000.00 | 0 |
| `ANNUAL_RATE` | 37.050 | 6.350 | 8.300 | 0 |
| `TERM_MONTHS` | 372 | 36 | 120 | 0 |
| `ORIG_FEE` | 20637.50 | 1875.00 | 8200.00 | 0 |

### Date aggregates

| Column | MIN | MAX |
|---|---|---|
| `FUNDED_DATE` | 2020-08-20 00:00:00 | 2023-03-10 00:00:00 |

### Low-cardinality distributions

| `PRODUCT_TYPE` | Rows |
|---|---|
| `EQUIP` | 2 |
| `LOC` | 1 |
| `TERM` | 2 |

| `STATUS` | Rows |
|---|---|
| `ACTIVE` | 5 |

| `TERM_MONTHS` | Rows |
|---|---|
| 36 | 1 |
| 60 | 1 |
| 72 | 1 |
| 84 | 1 |
| 120 | 1 |

### Semantic hazards

* `ANNUAL_RATE NUMBER(6,3)` stores the rate as a **percent** (`7.250` = 7.25 %/yr),
  while `LOAN_APPLICATION.DTI`/`LTV` store **ratios**. The two conventions coexist;
  `PKG_LENDING` divides `ANNUAL_RATE` by 100 (BR-SVC-002). Keep the percent
  convention and the 3-decimal scale — the priced rate is rounded to 2 decimals
  (BR-PRC-005) but the column carries 3, so a 3-decimal value is representable and
  must not be truncated to 2 during migration.
* `PRODUCT_TYPE` here has no `CHECK` although the same domain is constrained on
  `LOAN_APPLICATION`. This asymmetry is legacy behaviour: **do not** add the missing
  `CHECK` during migration.
* `APP_ID` is nullable and non-unique: the model permits a funded loan with no
  application and multiple loans per application. Current data has neither, so a
  verifier must compare row-for-row rather than assert the invariant.
* `ORIG_FEE NUMBER(12,2)` is narrower than `PRINCIPAL NUMBER(14,2)`; the TERM fee cap
  is 25 000 (BR-PRC-006), well inside the domain.

---

## 5. `PAYMENT_SCHEDULE`

**Primary key:** `PK_PAYMENT_SCHEDULE` (`LOAN_ID`, `PERIOD_NO`) — the only user-named constraint in the schema.
**Foreign keys:** `LOAN_ID` → `LOAN(LOAN_ID)` (`SYS_C008680`, `NO ACTION`).
**Unique constraints:** none beyond the PK.
**CHECK constraints:** 7 auto-generated `NOT NULL` checks (every column).
**Indexes:** `PK_PAYMENT_SCHEDULE` (unique, `LOAN_ID` asc, `PERIOD_NO` asc). No separate FK index — the PK's leading column covers `LOAN_ID` lookups.
**Sequence:** none.

| # | Column | Oracle type | Null? | Default | Postgres recommendation |
|---|---|---|---|---|---|
| 1 | `LOAN_ID` | `NUMBER(10,0)` | NOT NULL (PK1), FK | — | `numeric(10)` |
| 2 | `PERIOD_NO` | `NUMBER(4,0)` | NOT NULL (PK2) | — | `numeric(4)` |
| 3 | `DUE_DATE` | `DATE` | NOT NULL | — | `timestamp(0)` |
| 4 | `PAYMENT_AMT` | `NUMBER(12,2)` | NOT NULL | — | `numeric(12,2)` |
| 5 | `INTEREST_AMT` | `NUMBER(12,2)` | NOT NULL | — | `numeric(12,2)` |
| 6 | `PRINCIPAL_AMT` | `NUMBER(12,2)` | NOT NULL | — | `numeric(12,2)` |
| 7 | `BALANCE_AFTER` | `NUMBER(14,2)` | NOT NULL | — | `numeric(14,2)` |

### Numeric aggregates (all 372 rows)

| Column | SUM | MIN | MAX |
|---|---|---|---|
| `LOAN_ID` | 1068 | 1 | 5 |
| `PERIOD_NO` | 15954 | 1 | 120 |
| `PAYMENT_AMT` | 2571120.98 | 3560.62 | 9248.90 |
| `INTEREST_AMT` | 566120.98 | 24.02 | 4339.17 |
| `PRINCIPAL_AMT` | 2005000.00 | 2372.41 | 9200.22 |
| `BALANCE_AFTER` | 96183113.62 | 0.00 | 815090.70 |

### Date aggregates

| Column | MIN | MAX |
|---|---|---|
| `DUE_DATE` | 2020-09-20 00:00:00 | 2030-08-20 00:00:00 |

### Per-loan profile

| `LOAN_ID` | Rows | MIN `DUE_DATE` | MAX `DUE_DATE` | SUM `PAYMENT_AMT` | SUM `INTEREST_AMT` | SUM `PRINCIPAL_AMT` | MIN/MAX `PAYMENT_AMT` | MIN/MAX `INTEREST_AMT` | MIN/MAX `BALANCE_AFTER` |
|---|---|---|---|---|---|---|---|---|---|
| 1 | 84 | 2021-05-31 | 2028-04-30 | 575134.08 | 125134.08 | 450000.00 | 6846.83 / 6847.19 | 41.12 / 2718.75 | 0.00 / 445871.92 |
| 2 | 60 | 2022-03-01 | 2027-02-01 | 213656.67 | 38656.67 | 175000.00 | 3560.62 / 3560.95 | 24.02 / 1188.54 | 0.00 / 172627.59 |
| 3 | 120 | 2020-09-20 | 2030-08-20 | 1109816.83 | 289816.83 | 820000.00 | 9248.47 / 9248.90 | 48.68 / 4339.17 | 0.00 / 815090.70 |
| 4 | 36 | 2023-04-10 | 2026-03-10 | 277893.89 | 27893.89 | 250000.00 | 7719.27 / 7719.44 | 44.77 / 1458.33 | 0.00 / 243739.06 |
| 5 | 72 | 2022-01-01 | 2027-12-01 | 394619.51 | 84619.51 | 310000.00 | 5480.58 / 5480.83 | 37.65 / 2144.17 | 0.00 / 306663.34 |

Row counts equal `LOAN.TERM_MONTHS` for every loan (84/60/120/36/72 = 372), i.e. no
schedule terminated early (`principalPortion >= balance` / `balance <= 0` branches of
BR-AMT-002 did not fire for the seeded loans), and `SUM(PRINCIPAL_AMT)` equals
`LOAN.PRINCIPAL` exactly for all five loans.

### Semantic hazards

* `DUE_DATE` is `ADD_MONTHS(FUNDED_DATE, period)`. Oracle `ADD_MONTHS` clamps to
  month end and, for a last-day-of-month input, returns the last day of the target
  month (loan 1: funded 2021-04-30 → first due 2021-05-31, not 2021-05-30). Postgres
  `funded_date + interval '1 month' * n` returns 2021-05-30 for the same input — a
  silent date divergence on 84 rows of loan 1. Any Postgres schedule generator must
  reimplement `ADD_MONTHS` semantics (e.g. `date_trunc` + clamp), not use interval
  arithmetic. The migrated *data* must be copied as-is regardless.
* The final period's `PAYMENT_AMT` absorbs rounding drift (BR-AMT-002), so
  `PAYMENT_AMT` is not constant within a loan (see MIN/MAX above). Do not
  "normalise" it.
* `BALANCE_AFTER` reaching exactly `0.00` in the final period is relied on by
  `PKG_LENDING.GET_PAYOFF_AMOUNT`, which takes `MIN(BALANCE_AFTER)` over due dates
  ≤ as-of (BR-SVC-002) — i.e. after maturity the payoff balance is 0. Preserve the
  exact `0.00` values.
* No `CHECK` ties `PAYMENT_AMT` to `INTEREST_AMT + PRINCIPAL_AMT`; it holds in the
  seeded data but is not enforced. Do not add the constraint.

---

## 6. `PAYMENT`

**Primary key:** `PAYMENT_ID` (`SYS_C008687`).
**Foreign keys:** `LOAN_ID` → `LOAN(LOAN_ID)` (`SYS_C008688`, `NO ACTION`). `PERIOD_NO` is **not** a foreign key to `PAYMENT_SCHEDULE`.
**Unique constraints:** none beyond the PK — `(LOAN_ID, PERIOD_NO)` is **not** unique, so multiple payments per period are permitted.
**CHECK constraints:** 6 auto-generated `NOT NULL` checks (`LOAN_ID`, `PERIOD_NO`, `PAID_DATE`, `AMOUNT`, `DAYS_LATE`, `LATE_FEE`).
**Indexes:** `SYS_C008687` (unique, `PAYMENT_ID`), `IX_PAYMENT_LOAN` (non-unique, `LOAN_ID`).
**Sequence:** `SEQ_PAYMENT` (`START WITH 90000`, `INCREMENT BY 1`, `NOCYCLE`, `NOORDER`, `CACHE 20`, `LAST_NUMBER` = 90000, never drawn from).

| # | Column | Oracle type | Null? | Default | Postgres recommendation |
|---|---|---|---|---|---|
| 1 | `PAYMENT_ID` | `NUMBER(10,0)` | NOT NULL (PK) | — | `numeric(10)` PK |
| 2 | `LOAN_ID` | `NUMBER(10,0)` | NOT NULL, FK | — | `numeric(10)` FK |
| 3 | `PERIOD_NO` | `NUMBER(4,0)` | NOT NULL | — | `numeric(4)` |
| 4 | `PAID_DATE` | `DATE` | NOT NULL | — | `timestamp(0)` |
| 5 | `AMOUNT` | `NUMBER(12,2)` | NOT NULL | — | `numeric(12,2)` |
| 6 | `DAYS_LATE` | `NUMBER(4,0)` | NOT NULL | `0` | `numeric(4)` DEFAULT 0 |
| 7 | `LATE_FEE` | `NUMBER(10,2)` | NOT NULL | `0` | `numeric(10,2)` DEFAULT 0 |

### Numeric aggregates

| Column | SUM | MIN | MAX |
|---|---|---|---|
| `PAYMENT_ID` | 450015 | 90001 | 90005 |
| `LOAN_ID` | 8 | 1 | 2 |
| `PERIOD_NO` | 9 | 1 | 3 |
| `AMOUNT` | 24393.97 | 3563.79 | 6851.30 |
| `DAYS_LATE` | 18 | 0 | 14 |
| `LATE_FEE` | 150.00 | 0.00 | 150.00 |

### Date aggregates

| Column | MIN | MAX |
|---|---|---|
| `PAID_DATE` | 2021-06-01 00:00:00 | 2022-05-02 00:00:00 |

### Low-cardinality distributions

| `DAYS_LATE` | Rows |
|---|---|
| 0 | 2 |
| 1 | 1 |
| 3 | 1 |
| 14 | 1 |

| `LATE_FEE` | Rows |
|---|---|
| 0.00 | 4 |
| 150.00 | 1 |

Only loans 1 (2 payments) and 2 (3 payments) have history; loans 3–5 have none.
Every stored `LATE_FEE` equals `PKG_LENDING.CALC_LATE_FEE(AMOUNT, DAYS_LATE)`
(verified: 0 mismatching rows), including the row with `DAYS_LATE` = 14 where the
5 % fee (178.19) is capped to 150.00 (BR-SVC-001).

### Semantic hazards

* `LATE_FEE` is *stored*, not derived — `GET_PAYOFF_AMOUNT` sums the stored column
  (BR-SVC-002) and does not recompute it. A migration that recomputes fees instead of
  copying them would change payoff quotes.
* `LATE_FEE NUMBER(10,2)` allows values far above the $150 cap; the cap is code-only
  (BR-SVC-001). Do not encode the cap as a constraint.
* `DAYS_LATE` is stored, not derived from `PAID_DATE` vs `PAYMENT_SCHEDULE.DUE_DATE`
  (there is no FK to the schedule, and no constraint links them). Copy as-is.

---

## 7. Schema-level objects

### Sequences (current values as profiled)

| Sequence | `START WITH` (DDL) | `LAST_NUMBER` (live) | `INCREMENT BY` | `MIN_VALUE` | `MAX_VALUE` | Cycle | Order | Cache |
|---|---|---|---|---|---|---|---|---|
| `SEQ_LOAN_APPLICATION` | 1000 | 1000 | 1 | 1 | 1.0000E+28 | `NOCYCLE` | `NOORDER` | 20 |
| `SEQ_LOAN` | 5000 | 5000 | 1 | 1 | 1.0000E+28 | `NOCYCLE` | `NOORDER` | 20 |
| `SEQ_PAYMENT` | 90000 | 90000 | 1 | 1 | 1.0000E+28 | `NOCYCLE` | `NOORDER` | 20 |

`LAST_NUMBER` equals `START WITH` for all three: the seed data assigns keys
literally and no `NEXTVAL` has been consumed. `MAX_VALUE` is Oracle's default
`9999999999999999999999999999` (10^28−1); Postgres `bigint` sequences top out at
9223372036854775807, which is smaller but far beyond the reachable range.

### Indexes

| Index | Table | Columns | Unique | Source |
|---|---|---|---|---|
| `SYS_C008649` | `BORROWER` | `BORROWER_ID` | yes | PK |
| `SYS_C008650` | `BORROWER` | `TAX_ID` | yes | UNIQUE |
| `SYS_C008659` | `LOAN_APPLICATION` | `APP_ID` | yes | PK |
| `IX_APP_BORROWER` | `LOAN_APPLICATION` | `BORROWER_ID` | no | explicit DDL |
| `SYS_C008669` | `LOAN` | `LOAN_ID` | yes | PK |
| `IX_LOAN_BORROWER` | `LOAN` | `BORROWER_ID` | no | explicit DDL |
| `PK_PAYMENT_SCHEDULE` | `PAYMENT_SCHEDULE` | `LOAN_ID`, `PERIOD_NO` | yes | PK |
| `SYS_C008687` | `PAYMENT` | `PAYMENT_ID` | yes | PK |
| `IX_PAYMENT_LOAN` | `PAYMENT` | `LOAN_ID` | no | explicit DDL |

All indexes are `NORMAL` (B-tree), all columns ascending.

### Referential graph

```
BORROWER ──< LOAN_APPLICATION ──< LOAN ──< PAYMENT_SCHEDULE
    └──────────────────────────< LOAN ──< PAYMENT
```

All four FKs are `NO ACTION` / `NOT DEFERRABLE` / `VALIDATED` / `ENABLED`; there is no
`ON DELETE CASCADE` and no `ON UPDATE` rule anywhere. Deleting a parent row is
therefore blocked by the database. (`docs/dependency-graph.md`, owned by another
workstream, covers code-level dependencies.)

### PL/SQL objects

`PKG_LENDING` (package + body, both `VALID`): `CALC_LATE_FEE` (BR-SVC-001) and
`GET_PAYOFF_AMOUNT` (BR-SVC-002). Both are read-only with respect to the tables.
Not profiled further here — `docs/business-rules.md` (another workstream) owns the
behavioural spec.

---

## 8. Declarative in-database rules (BR-DAT family) and hazards

Rule IDs follow the orchestrator's namespace; the BR-DAT family is extended below
with the next free numbers.

| ID | Rule | Enforced by |
|---|---|---|
| BR-DAT-001 | `BORROWER.BORROWER_ID` is the PK; caller-assigned (no sequence, no identity) | `SYS_C008649` |
| BR-DAT-002 | `BORROWER.TAX_ID` is unique | `SYS_C008650` |
| BR-DAT-003 | `BORROWER`: `LEGAL_NAME`, `TAX_ID`, `CREDIT_SCORE`, `DEPOSIT_BALANCE`, `YEARS_IN_BUSINESS`, `CREATED_AT` are `NOT NULL` | `SYS_C008643`–`SYS_C008648` |
| BR-DAT-004 | `BORROWER.DEPOSIT_BALANCE` defaults to `0` | column default |
| BR-DAT-005 | `BORROWER.YEARS_IN_BUSINESS` defaults to `0` | column default |
| BR-DAT-006 | `BORROWER.CREATED_AT` defaults to `SYSDATE` | column default |
| BR-DAT-007 | `LOAN_APPLICATION.APP_ID` is the PK | `SYS_C008659` |
| BR-DAT-008 | `LOAN_APPLICATION.BORROWER_ID` must reference an existing borrower | `SYS_C008660` (FK, `NO ACTION`) |
| BR-DAT-009 | `LOAN_APPLICATION.PRODUCT_TYPE ∈ {TERM, LOC, EQUIP}` | `SYS_C008658` (CHECK) |
| BR-DAT-010 | `LOAN_APPLICATION.STATUS` defaults to `'SUBMITTED'` and is otherwise unconstrained (max 20 bytes) | column default + `NOT NULL` |
| BR-DAT-011 | `LOAN_APPLICATION.CREATED_AT` defaults to `SYSDATE` | column default |
| BR-DAT-012 | `LOAN_APPLICATION.DTI` / `LTV` are optional (nullable); all other columns `NOT NULL` | nullability |
| BR-DAT-013 | `LOAN.LOAN_ID` is the PK | `SYS_C008669` |
| BR-DAT-014 | `LOAN.APP_ID` is an optional, non-unique reference to an application | `SYS_C008670` (FK), nullable |
| BR-DAT-015 | `LOAN.BORROWER_ID` must reference an existing borrower | `SYS_C008671` (FK) |
| BR-DAT-016 | `LOAN.STATUS` defaults to `'ACTIVE'`, otherwise unconstrained | column default + `NOT NULL` |
| BR-DAT-017 | `LOAN.PRODUCT_TYPE` is **not** value-constrained (asymmetric with BR-DAT-009) | absence of a CHECK |
| BR-DAT-018 | `PAYMENT_SCHEDULE` is keyed by `(LOAN_ID, PERIOD_NO)` | `PK_PAYMENT_SCHEDULE` |
| BR-DAT-019 | `PAYMENT_SCHEDULE.LOAN_ID` must reference an existing loan | `SYS_C008680` (FK) |
| BR-DAT-020 | `PAYMENT.PAYMENT_ID` is the PK | `SYS_C008687` |
| BR-DAT-021 | `PAYMENT.LOAN_ID` must reference an existing loan; `PERIOD_NO` is unvalidated and `(LOAN_ID, PERIOD_NO)` is not unique | `SYS_C008688` (FK), absence of further constraints |
| BR-DAT-022 | `PAYMENT.DAYS_LATE` and `PAYMENT.LATE_FEE` default to `0` | column defaults |
| BR-DAT-023 | Key generators start at `SEQ_LOAN_APPLICATION` 1000, `SEQ_LOAN` 5000, `SEQ_PAYMENT` 90000, increment 1, `NOCYCLE`, cache 20 | sequences |
| BR-DAT-024 | FK-supporting non-unique indexes exist on `LOAN_APPLICATION(BORROWER_ID)`, `LOAN(BORROWER_ID)`, `PAYMENT(LOAN_ID)` | explicit DDL |
| BR-DAT-025 | No cascade: parent deletion is rejected while children exist | all FKs `NO ACTION` |
| BR-DAT-026 | Value domains are enforced only by `NUMBER(p,s)` precision/scale (e.g. `DTI` ≤ 99.9999, `CREDIT_SCORE` ≤ 9999, money ≤ 999 999 999 999.99) | column types |
| BR-DAT-027 | No positivity/range `CHECK`s on `AMOUNT`, `PRINCIPAL`, `TERM_MONTHS`, `ANNUAL_RATE`, `CREDIT_SCORE`, `DAYS_LATE`, `LATE_FEE` — all business limits (BR-ELG-*, BR-PRC-*, BR-SVC-*) are code-side only | absence of CHECKs |
| BR-DAT-028 | `DATE` columns carry a time component with 1-second resolution; all current values are exactly midnight | column type + data |

### Migration hazards

| # | Hazard | Detail |
|---|---|---|
| H-01 | **Sequence values sit below existing keys** | `SEQ_PAYMENT.LAST_NUMBER` = 90000 while `MAX(PAYMENT_ID)` = 90005: the first `NEXTVAL` would collide with an existing PK. `SEQ_LOAN_APPLICATION` (1000) and `SEQ_LOAN` (5000) are above their current maxima (7 and 5) but the seeded keys were assigned literally, not from the sequences. Carry the sequences over with these exact values (the baseline records them) and treat resynchronisation as an explicit, separately-approved migration decision — silently bumping them changes behaviour. |
| H-02 | **`ADD_MONTHS` vs `+ interval '1 month'`** | See §5: end-of-month clamping differs. Affects any regenerated schedule, not the copied data. |
| H-03 | **`ROUND` half-away-from-zero** | Oracle `ROUND` (used in `PKG_LENDING` and `generate_schedules.sql`) rounds halves away from zero. Postgres `round(numeric)` also rounds half away from zero, but `round(double precision)` rounds half to even — another reason every money column must map to `numeric`, never to floating point (BR-SVC-001, BR-AMT-001/002 depend on it). |
| H-04 | **System-generated constraint names are not stable** | Every constraint except `PK_PAYMENT_SCHEDULE` is named `SYS_Cnnnnnn`; the numbers change on each rebuild of the Oracle database. Names must not be used as a parity key (the checksum baseline deliberately excludes them), and the Postgres DDL should use explicit names. |
| H-05 | **`DATE` → `date` loses the default's time-of-day** | Current data is all midnight, but `DEFAULT SYSDATE` writes a time. Mapping to `date` silently truncates future writes; `timestamp(0)` does not. |
| H-06 | **`VARCHAR2` byte vs character length** | `NLS_LENGTH_SEMANTICS=BYTE`: `VARCHAR2(200)` = 200 *bytes*. Postgres `varchar(200)` = 200 *characters*. Identical for the current all-ASCII data; a non-ASCII `LEGAL_NAME` would be accepted by Postgres and rejected by Oracle. |
| H-07 | **Trailing/empty strings** | Oracle treats `''` as `NULL`; Postgres does not. No current text column contains an empty string, but a migrated writer that stores `''` would produce a row Oracle could never have produced — and a checksum mismatch (`\N` vs empty token). |
| H-08 | **`NUMBER` scale must be declared, not inferred** | `ANNUAL_RATE` is scale 3 while all money is scale 2 and ratios are scale 4. A uniform `numeric(14,2)` mapping would silently round rates and ratios and break the checksum baseline. |

---

## 9. Parity artefacts

`database/checks/` contains the re-runnable harness and the committed Oracle
baseline (row counts, exact per-numeric-column `SUM`s, per-row SHA-256 hashes and a
per-table hash chain, plus sequence values). See `database/checks/README.md` for the
exact canonical-formatting rules a Postgres implementation must follow to reproduce
the baseline byte-for-byte.
