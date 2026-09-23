# Oracle data profile — LENDING schema

Phase 1 baseline for the Oracle → Postgres modernization. Everything below was
read from the Oracle data dictionary (`ALL_TAB_COLUMNS`, `ALL_CONSTRAINTS`,
`ALL_CONS_COLUMNS`, `ALL_INDEXES`, `ALL_IND_COLUMNS`, `ALL_SEQUENCES`) and from
aggregate queries against a freshly initialised container, **not** from
re-reading `database/schema.sql`.

* Source: `gvenzl/oracle-free:23-slim` (Oracle Database 23c Free), service
  `FREEPDB1`, schema owner `LENDING`, seeded with
  `docker compose up -d && ./database/setup-db.sh`.
* Database character set `AL32UTF8`, national `AL16UTF16`, length semantics
  `BYTE`. Session NLS as shipped: `NLS_LANGUAGE=AMERICAN`,
  `NLS_TERRITORY=AMERICA`, `NLS_SORT=BINARY`, `NLS_COMP=BINARY`,
  `NLS_NUMERIC_CHARACTERS='.,'`, `NLS_DATE_FORMAT='DD-MON-RR'`.
* Machine-checkable companion: `database/checks/` (`baseline.json` +
  re-runnable script).

Table order below follows the FK dependency order:
`BORROWER → LOAN_APPLICATION → LOAN → PAYMENT_SCHEDULE / PAYMENT`.

---

## 1. Structure

### 1.1 BORROWER — 8 rows

| # | Column | Oracle type | Prec | Scale | Null? | Default | Postgres recommendation |
| --- | --- | --- | --- | --- | --- | --- | --- |
| 1 | `BORROWER_ID` | `NUMBER(10,0)` | 10 | 0 | NOT NULL | – | `integer` (PK) |
| 2 | `LEGAL_NAME` | `VARCHAR2(200 BYTE)` | – | – | NOT NULL | – | `varchar(200)` |
| 3 | `TAX_ID` | `VARCHAR2(20 BYTE)` | – | – | NOT NULL | – | `varchar(20)` |
| 4 | `CREDIT_SCORE` | `NUMBER(4,0)` | 4 | 0 | NOT NULL | – | `smallint` |
| 5 | `DEPOSIT_BALANCE` | `NUMBER(14,2)` | 14 | 2 | NOT NULL | `0` | `numeric(14,2)` default `0` |
| 6 | `YEARS_IN_BUSINESS` | `NUMBER(3,0)` | 3 | 0 | NOT NULL | `0` | `smallint` default `0` |
| 7 | `CREATED_AT` | `DATE` | – | – | NOT NULL | `SYSDATE` | `timestamp(0)` default `localtimestamp(0)` |

Constraints: PK on `BORROWER_ID` (system-named), UNIQUE on `TAX_ID`
(system-named), six system-generated NOT NULL check constraints (one per
non-nullable column other than the PK column, which is NOT NULL via the PK).
Indexes: unique index on `BORROWER_ID` (PK), unique index on `TAX_ID` (UNIQUE).
No user-named indexes.

### 1.2 LOAN_APPLICATION — 7 rows

| # | Column | Oracle type | Prec | Scale | Null? | Default | Postgres recommendation |
| --- | --- | --- | --- | --- | --- | --- | --- |
| 1 | `APP_ID` | `NUMBER(10,0)` | 10 | 0 | NOT NULL | – | `integer` (PK) |
| 2 | `BORROWER_ID` | `NUMBER(10,0)` | 10 | 0 | NOT NULL | – | `integer` FK → `borrower` |
| 3 | `PRODUCT_TYPE` | `VARCHAR2(10 BYTE)` | – | – | NOT NULL | – | `varchar(10)` + CHECK |
| 4 | `AMOUNT` | `NUMBER(14,2)` | 14 | 2 | NOT NULL | – | `numeric(14,2)` |
| 5 | `TERM_MONTHS` | `NUMBER(4,0)` | 4 | 0 | NOT NULL | – | `smallint` |
| 6 | `CREDIT_SCORE` | `NUMBER(4,0)` | 4 | 0 | NOT NULL | – | `smallint` |
| 7 | `DTI` | `NUMBER(6,4)` | 6 | 4 | NULL | – | `numeric(6,4)` |
| 8 | `LTV` | `NUMBER(6,4)` | 6 | 4 | NULL | – | `numeric(6,4)` |
| 9 | `STATUS` | `VARCHAR2(20 BYTE)` | – | – | NOT NULL | `'SUBMITTED'` | `varchar(20)` default `'SUBMITTED'` |
| 10 | `CREATED_AT` | `DATE` | – | – | NOT NULL | `SYSDATE` | `timestamp(0)` default `localtimestamp(0)` |

Constraints: PK on `APP_ID`; FK `BORROWER_ID → BORROWER(BORROWER_ID)`
(NO ACTION / not deferrable, like every FK here); CHECK
`PRODUCT_TYPE IN ('TERM','LOC','EQUIP')`; seven NOT NULL checks.
Indexes: unique PK index on `APP_ID`; `IX_APP_BORROWER` (non-unique) on
`BORROWER_ID`.

Note there is **no** CHECK on `STATUS` — the value set is enforced only by
application code (see §3.4).

### 1.3 LOAN — 5 rows

| # | Column | Oracle type | Prec | Scale | Null? | Default | Postgres recommendation |
| --- | --- | --- | --- | --- | --- | --- | --- |
| 1 | `LOAN_ID` | `NUMBER(10,0)` | 10 | 0 | NOT NULL | – | `integer` (PK) |
| 2 | `APP_ID` | `NUMBER(10,0)` | 10 | 0 | **NULL** | – | `integer` FK → `loan_application`, nullable |
| 3 | `BORROWER_ID` | `NUMBER(10,0)` | 10 | 0 | NOT NULL | – | `integer` FK → `borrower` |
| 4 | `PRODUCT_TYPE` | `VARCHAR2(10 BYTE)` | – | – | NOT NULL | – | `varchar(10)` (no CHECK in Oracle) |
| 5 | `PRINCIPAL` | `NUMBER(14,2)` | 14 | 2 | NOT NULL | – | `numeric(14,2)` |
| 6 | `ANNUAL_RATE` | `NUMBER(6,3)` | 6 | 3 | NOT NULL | – | `numeric(6,3)` |
| 7 | `TERM_MONTHS` | `NUMBER(4,0)` | 4 | 0 | NOT NULL | – | `smallint` |
| 8 | `ORIG_FEE` | `NUMBER(12,2)` | 12 | 2 | NOT NULL | – | `numeric(12,2)` |
| 9 | `FUNDED_DATE` | `DATE` | – | – | NOT NULL | – | `timestamp(0)` |
| 10 | `STATUS` | `VARCHAR2(20 BYTE)` | – | – | NOT NULL | `'ACTIVE'` | `varchar(20)` default `'ACTIVE'` |

Constraints: PK on `LOAN_ID`; FK `APP_ID → LOAN_APPLICATION(APP_ID)`;
FK `BORROWER_ID → BORROWER(BORROWER_ID)`; eight NOT NULL checks.
Indexes: unique PK index on `LOAN_ID`; `IX_LOAN_BORROWER` (non-unique) on
`BORROWER_ID`. `APP_ID` is a FK with **no** supporting index and no UNIQUE
constraint — nothing at the database level prevents two loans from pointing at
one application.

### 1.4 PAYMENT_SCHEDULE — 372 rows

| # | Column | Oracle type | Prec | Scale | Null? | Default | Postgres recommendation |
| --- | --- | --- | --- | --- | --- | --- | --- |
| 1 | `LOAN_ID` | `NUMBER(10,0)` | 10 | 0 | NOT NULL | – | `integer`, PK part 1, FK → `loan` |
| 2 | `PERIOD_NO` | `NUMBER(4,0)` | 4 | 0 | NOT NULL | – | `smallint`, PK part 2 |
| 3 | `DUE_DATE` | `DATE` | – | – | NOT NULL | – | `timestamp(0)` |
| 4 | `PAYMENT_AMT` | `NUMBER(12,2)` | 12 | 2 | NOT NULL | – | `numeric(12,2)` |
| 5 | `INTEREST_AMT` | `NUMBER(12,2)` | 12 | 2 | NOT NULL | – | `numeric(12,2)` |
| 6 | `PRINCIPAL_AMT` | `NUMBER(12,2)` | 12 | 2 | NOT NULL | – | `numeric(12,2)` |
| 7 | `BALANCE_AFTER` | `NUMBER(14,2)` | 14 | 2 | NOT NULL | – | `numeric(14,2)` |

Constraints: `PK_PAYMENT_SCHEDULE` (the only user-named constraint in the
schema) on `(LOAN_ID, PERIOD_NO)`; FK `LOAN_ID → LOAN(LOAN_ID)`; seven NOT NULL
checks. Indexes: unique index `PK_PAYMENT_SCHEDULE` on `(LOAN_ID ASC,
PERIOD_NO ASC)` — which also serves the FK.

### 1.5 PAYMENT — 5 rows

| # | Column | Oracle type | Prec | Scale | Null? | Default | Postgres recommendation |
| --- | --- | --- | --- | --- | --- | --- | --- |
| 1 | `PAYMENT_ID` | `NUMBER(10,0)` | 10 | 0 | NOT NULL | – | `integer` (PK) |
| 2 | `LOAN_ID` | `NUMBER(10,0)` | 10 | 0 | NOT NULL | – | `integer` FK → `loan` |
| 3 | `PERIOD_NO` | `NUMBER(4,0)` | 4 | 0 | NOT NULL | – | `smallint` |
| 4 | `PAID_DATE` | `DATE` | – | – | NOT NULL | – | `timestamp(0)` |
| 5 | `AMOUNT` | `NUMBER(12,2)` | 12 | 2 | NOT NULL | – | `numeric(12,2)` |
| 6 | `DAYS_LATE` | `NUMBER(4,0)` | 4 | 0 | NOT NULL | `0` | `smallint` default `0` |
| 7 | `LATE_FEE` | `NUMBER(10,2)` | 10 | 2 | NOT NULL | `0` | `numeric(10,2)` default `0` |

Constraints: PK on `PAYMENT_ID`; FK `LOAN_ID → LOAN(LOAN_ID)`; six NOT NULL
checks. Indexes: unique PK index on `PAYMENT_ID`; `IX_PAYMENT_LOAN`
(non-unique) on `LOAN_ID`.

There is **no** FK from `(LOAN_ID, PERIOD_NO)` to `PAYMENT_SCHEDULE`, so a
payment may reference a period that does not exist in the schedule.

### 1.6 Constraint inventory

All constraints are `ENABLED`, `VALIDATED`, `NOT DEFERRABLE`.

| Kind | Count | Notes |
| --- | --- | --- |
| Primary key | 5 | 4 system-named, 1 user-named (`PK_PAYMENT_SCHEDULE`) |
| Unique | 1 | `BORROWER.TAX_ID` |
| Foreign key | 5 | all `NO ACTION` (Oracle default); none `ON DELETE CASCADE` |
| Check (business) | 1 | `LOAN_APPLICATION.PRODUCT_TYPE IN ('TERM','LOC','EQUIP')` |
| Check (NOT NULL) | 34 | system-generated, one per non-nullable column |

**Migration hazard:** every constraint except `PK_PAYMENT_SCHEDULE` carries a
system-generated name (`SYS_C008717`, …). These come from an instance-wide
counter — on a clean container they happen to come out the same each time, but
they depend on how many objects the instance has created, so they are not
stable identifiers and nothing should assert on them. The Postgres DDL should
name every constraint explicitly; `database/checks/baseline.json` deliberately
contains no constraint names.

### 1.7 Sequences

| Sequence | `LAST_NUMBER` | Increment | Min | Max | Cycle | Cache |
| --- | --- | --- | --- | --- | --- | --- |
| `SEQ_LOAN_APPLICATION` | 1000 | 1 | 1 | 10^28−1 | N | 20 |
| `SEQ_LOAN` | 5000 | 1 | 1 | 10^28−1 | N | 20 |
| `SEQ_PAYMENT` | 90000 | 1 | 1 | 10^28−1 | N | 20 |

All three are untouched after seeding (`LAST_NUMBER` equals the declared
`START WITH`), because the seed data uses literal IDs. Note the collision risk
this creates: `LOAN_APPLICATION` already contains `APP_ID` 1–7 while
`SEQ_LOAN_APPLICATION` starts at 1000, and `PAYMENT` contains 90001–90005 while
`SEQ_PAYMENT` starts at 90000 — the very first `SEQ_PAYMENT.NEXTVAL` (90000) is
free, but a Postgres `GENERATED BY DEFAULT AS IDENTITY` conversion must set the
sequence start explicitly rather than let Postgres infer it.

`LAST_NUMBER` in Oracle is the next value the instance will serve from cache,
not the last value issued; after a restart with cached values outstanding it
can jump by up to `CACHE` (20). It is recorded in the baseline as information
for the migration, not as a strict equality check.

---

## 2. Volumes and aggregates

### 2.1 Row counts

| Table | Rows |
| --- | --- |
| `BORROWER` | 8 |
| `LOAN_APPLICATION` | 7 |
| `LOAN` | 5 |
| `PAYMENT_SCHEDULE` | 372 |
| `PAYMENT` | 5 |

`PAYMENT_SCHEDULE` rows per loan: loan 1 → 84, loan 2 → 60, loan 3 → 120,
loan 4 → 36, loan 5 → 72 (= each loan's `TERM_MONTHS`, i.e. no schedule is
truncated early by the drift-absorption `EXIT WHEN v_balance <= 0`).

### 2.2 Numeric columns — SUM / MIN / MAX

| Table | Column | SUM | MIN | MAX |
| --- | --- | --- | --- | --- |
| `BORROWER` | `BORROWER_ID` | 36 | 1 | 8 |
| `BORROWER` | `CREDIT_SCORE` | 5591 | 631 | 778 |
| `BORROWER` | `DEPOSIT_BALANCE` | 1225000.00 | 12000.00 | 505000.00 |
| `BORROWER` | `YEARS_IN_BUSINESS` | 74 | 3 | 18 |
| `LOAN_APPLICATION` | `APP_ID` | 28 | 1 | 7 |
| `LOAN_APPLICATION` | `BORROWER_ID` | 30 | 1 | 8 |
| `LOAN_APPLICATION` | `AMOUNT` | 2240000.00 | 95000.00 | 820000.00 |
| `LOAN_APPLICATION` | `TERM_MONTHS` | 480 | 36 | 120 |
| `LOAN_APPLICATION` | `CREDIT_SCORE` | 4960 | 655 | 778 |
| `LOAN_APPLICATION` | `DTI` | 2.4140 | 0.2210 | 0.4380 |
| `LOAN_APPLICATION` | `LTV` | 5.2200 | 0.5500 | 0.8800 |
| `LOAN` | `LOAN_ID` | 15 | 1 | 5 |
| `LOAN` | `APP_ID` | 15 | 1 | 5 |
| `LOAN` | `BORROWER_ID` | 18 | 1 | 7 |
| `LOAN` | `PRINCIPAL` | 2005000.00 | 175000.00 | 820000.00 |
| `LOAN` | `ANNUAL_RATE` | 37.050 | 6.350 | 8.300 |
| `LOAN` | `TERM_MONTHS` | 372 | 36 | 120 |
| `LOAN` | `ORIG_FEE` | 20637.50 | 1875.00 | 8200.00 |
| `PAYMENT_SCHEDULE` | `LOAN_ID` | 1068 | 1 | 5 |
| `PAYMENT_SCHEDULE` | `PERIOD_NO` | 15954 | 1 | 120 |
| `PAYMENT_SCHEDULE` | `PAYMENT_AMT` | 2571120.98 | 3560.62 | 9248.90 |
| `PAYMENT_SCHEDULE` | `INTEREST_AMT` | 566120.98 | 24.02 | 4339.17 |
| `PAYMENT_SCHEDULE` | `PRINCIPAL_AMT` | 2005000.00 | 2372.41 | 9200.22 |
| `PAYMENT_SCHEDULE` | `BALANCE_AFTER` | 96183113.62 | 0.00 | 815090.70 |
| `PAYMENT` | `PAYMENT_ID` | 450015 | 90001 | 90005 |
| `PAYMENT` | `LOAN_ID` | 8 | 1 | 2 |
| `PAYMENT` | `PERIOD_NO` | 9 | 1 | 3 |
| `PAYMENT` | `AMOUNT` | 24393.97 | 3563.79 | 6851.30 |
| `PAYMENT` | `DAYS_LATE` | 18 | 0 | 14 |
| `PAYMENT` | `LATE_FEE` | 150.00 | 0.00 | 150.00 |

Two internal-consistency facts worth keeping as migration assertions:
`SUM(PAYMENT_SCHEDULE.PRINCIPAL_AMT) = SUM(LOAN.PRINCIPAL) = 2005000.00`, and
`SUM(PAYMENT_AMT) − SUM(INTEREST_AMT) = 2005000.00`.

### 2.3 Date columns — MIN / MAX

| Table | Column | MIN | MAX | Rows with non-zero time |
| --- | --- | --- | --- | --- |
| `BORROWER` | `CREATED_AT` | 2008-02-25 00:00:00 | 2020-09-17 00:00:00 | 0 |
| `LOAN_APPLICATION` | `CREATED_AT` | 2020-08-03 00:00:00 | 2024-01-22 00:00:00 | 0 |
| `LOAN` | `FUNDED_DATE` | 2020-08-20 00:00:00 | 2023-03-10 00:00:00 | 0 |
| `PAYMENT_SCHEDULE` | `DUE_DATE` | 2020-09-20 00:00:00 | 2030-08-20 00:00:00 | 0 |
| `PAYMENT` | `PAID_DATE` | 2021-06-01 00:00:00 | 2022-05-02 00:00:00 | 0 |

Every seeded `DATE` has a midnight time component, but the type still carries
one — see §3.1.

### 2.4 Low-cardinality distributions

| Column | Value | Rows |
| --- | --- | --- |
| `LOAN_APPLICATION.STATUS` | `DECLINED` | 1 |
| `LOAN_APPLICATION.STATUS` | `FUNDED` | 5 |
| `LOAN_APPLICATION.STATUS` | `SUBMITTED` | 1 |
| `LOAN_APPLICATION.PRODUCT_TYPE` | `EQUIP` | 2 |
| `LOAN_APPLICATION.PRODUCT_TYPE` | `LOC` | 1 |
| `LOAN_APPLICATION.PRODUCT_TYPE` | `TERM` | 4 |
| `LOAN.STATUS` | `ACTIVE` | 5 |
| `LOAN.PRODUCT_TYPE` | `EQUIP` | 2 |
| `LOAN.PRODUCT_TYPE` | `LOC` | 1 |
| `LOAN.PRODUCT_TYPE` | `TERM` | 2 |
| `LOAN.TERM_MONTHS` | 36 / 60 / 72 / 84 / 120 | 1 each |

The observed values are not the full domain: nothing constrains `STATUS` in the
database, the desktop client only ever inserts `'SUBMITTED'`
(`LoanApplicationForm.cs`), and the seed supplies `FUNDED`/`DECLINED`
directly — so the set of statuses a live system can hold is unknown from the
data alone. Do not derive a Postgres `enum` from these five observed values;
keep `varchar` (optionally with a CHECK agreed with the business) so an unknown
status neither fails to load nor changes the column's type identity.

### 2.5 NULL and cardinality notes

* `LOAN_APPLICATION.DTI` / `.LTV`: nullable, **0 NULLs** present.
* `LOAN.APP_ID`: nullable, **0 NULLs** present (all 5 loans reference an
  application, 1:1 with `APP_ID` 1–5).
* `BORROWER.LEGAL_NAME`: max length 27 characters of a declared 200.
* `BORROWER.TAX_ID`: 8 distinct values in 8 rows (UNIQUE holds).
* Borrowers 6 and 8 have no loan; borrower 4 has only a declined application.

---

## 3. Postgres type-mapping recommendations

### 3.1 `DATE` → `timestamp(0)` — the highest-risk mapping

Oracle `DATE` is a date **and** a time to second precision. Postgres `date` has
no time component, so mapping `DATE → date` silently truncates and makes any
row whose time is non-zero compare equal when it should not. Today all 372+20
date values are at midnight (§2.3), so a `date` mapping would *appear* to work
on the seed data and then diverge in production.

Recommendation: `timestamp(0) without time zone`, rendered as
`YYYY-MM-DD HH24:MI:SS` in every comparison.

Do **not** use `timestamptz`: Oracle `DATE` has no zone, and `timestamptz`
renders differently per session `TimeZone`, which would make checksums
environment-dependent.

Affected: `BORROWER.CREATED_AT`, `LOAN_APPLICATION.CREATED_AT`,
`LOAN.FUNDED_DATE`, `PAYMENT_SCHEDULE.DUE_DATE`, `PAYMENT.PAID_DATE`.

Related: Oracle `SYSDATE` defaults become `localtimestamp(0)` (server local,
zone-less), **not** `now()`/`current_timestamp` (which are `timestamptz` and
carry sub-second precision).

### 3.2 `NUMBER(p,s)` → `numeric(p,s)`

| Oracle | Postgres | Columns |
| --- | --- | --- |
| `NUMBER(14,2)` | `numeric(14,2)` | `DEPOSIT_BALANCE`, `AMOUNT`, `PRINCIPAL`, `BALANCE_AFTER` |
| `NUMBER(12,2)` | `numeric(12,2)` | `ORIG_FEE`, `PAYMENT_AMT`, `INTEREST_AMT`, `PRINCIPAL_AMT`, `AMOUNT` |
| `NUMBER(10,2)` | `numeric(10,2)` | `LATE_FEE` |
| `NUMBER(6,3)` | `numeric(6,3)` | `ANNUAL_RATE` |
| `NUMBER(6,4)` | `numeric(6,4)` | `DTI`, `LTV` |
| `NUMBER(10,0)` | `integer` | all `*_ID` columns (max 90005 ≪ 2^31) |
| `NUMBER(4,0)` | `smallint` | `CREDIT_SCORE`, `TERM_MONTHS`, `PERIOD_NO`, `DAYS_LATE` |
| `NUMBER(3,0)` | `smallint` | `YEARS_IN_BUSINESS` |

Comparison-affecting caveats:

* **Never map a money column to `double precision`/`real`.** Binary floats
  reproduce neither Oracle's decimal arithmetic nor the checksum text
  rendering; `2571120.98` would not round-trip.
* `numeric(p,s)` in Postgres allows `p` **total** digits like Oracle, so the
  declared precisions transfer 1:1. `NUMBER(4,0)` permits up to 9999 while
  `smallint` permits 32767 — wider, not narrower, so no data is lost, but the
  4-digit domain limit is no longer enforced; add a CHECK if that matters
  (`CREDIT_SCORE` in particular).
* `NUMBER(10,0)` reaches 9,999,999,999 > `int4`. Current data is tiny, but if
  IDs are ever allowed to grow to the declared precision, use `bigint`.
* Trailing-zero rendering differs from Oracle's default: Postgres
  `numeric(6,3)` renders `7.25` as `7.250` (scale preserved), which matches the
  baseline's fixed-scale formatting — but a cast to `text` from an
  *unconstrained* `numeric` would render `7.25` and break the hash. Always keep
  the declared scale on the column.
* `SUM()` over `numeric` keeps the scale in both engines; over `smallint`
  Postgres returns `bigint`, over `integer` it returns `numeric` — cast before
  formatting.

### 3.3 `VARCHAR2(n BYTE)` → `varchar(n)`

Oracle's lengths here are **byte** semantics (`NLS_LENGTH_SEMANTICS=BYTE`);
Postgres `varchar(n)` counts **characters**. For the current ASCII-only data the
two are identical, and character semantics are strictly more permissive, so no
value can fail to fit. The only behavioural difference is that a multi-byte
name that Oracle would reject (e.g. 200 characters of 2-byte UTF-8 in
`LEGAL_NAME`) will be accepted by Postgres.

Also differing, and relevant to comparisons:

* **Empty string vs NULL.** Oracle treats `''` as NULL; Postgres does not.
  Application code that writes `''` will produce a NOT NULL violation in
  Oracle but a stored empty string in Postgres — and a different row hash.
  The checksum encodes NULL as `\N` specifically so this shows up.
* **Trailing spaces.** These columns are `VARCHAR2`/`varchar`, so trailing
  spaces are significant in both engines. Do not migrate to `char(n)`, which
  blank-pads in Postgres and would change every hash.
* **Collation.** Oracle runs `NLS_SORT=BINARY`; use Postgres `C`/`ucs_basic`
  collation for equality- and ordering-sensitive work. The checksum suite
  sidesteps this by ordering only on numeric primary keys.

### 3.4 Constraints, sequences, identifiers

* Give every Postgres constraint an explicit name; the Oracle names are
  system-generated and unstable (§1.6).
* Oracle identifiers are stored upper-case and folded by the parser; Postgres
  folds to lower-case. Use unquoted lower-case names throughout and never mix
  in quoted identifiers, or ORM-generated SQL will diverge.
* The `PRODUCT_TYPE` CHECK exists only on `LOAN_APPLICATION`, not on `LOAN`.
  Reproduce that asymmetry as-is in Phase 1; tightening it is a behaviour
  change that would need its own migration and parity evidence.
* Model the three sequences as explicit `CREATE SEQUENCE … START WITH` values
  matching §1.7 (or identity columns with an explicit start), not as
  `serial`/`identity` defaults derived from `max(id)`.
* Oracle FKs are `NO ACTION` and non-deferrable; write that explicitly rather
  than relying on defaults, and keep the missing index on `LOAN.APP_ID` in mind
  when Postgres row-locks the parent on delete.

### 3.5 Mapping summary — what could change comparison results

| Risk | Mapping | Consequence if done naively |
| --- | --- | --- |
| High | `DATE` → `date` | time-of-day silently dropped; invisible on today's data |
| High | `DATE` → `timestamptz` | value shifts with session `TimeZone` |
| High | `NUMBER(p,s)` → `double precision` | rounding/representation drift in money totals |
| Medium | unconstrained `numeric` | trailing zeros lost; `7.25` ≠ `7.250` in the hash |
| Medium | `''` vs NULL semantics | NULL columns silently become empty strings |
| Medium | `varchar` → `char(n)` | blank padding changes every text hash |
| Medium | non-`C` collation with text ordering | row order (and any ordered hash) changes |
| Low | `NUMBER(10,0)` → `integer` | fine today; overflows at the declared precision |
| Low | `NUMBER(4,0)` → `smallint` | domain widened; add CHECKs if the limit matters |
| Low | system constraint names | any assertion on names breaks on re-init |

---

## 4. How to reproduce

```bash
cd <repo root>
docker compose up -d && ./database/setup-db.sh
bash database/checks/run-checksums.sh --check   # verifies committed baseline.json
```

The structural and aggregate figures above come from the same freshly seeded
database as `database/checks/baseline.json`; see `database/checks/README.md`
for the exact checksum algorithm.
