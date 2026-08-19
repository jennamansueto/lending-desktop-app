# Data Profile — Oracle System of Record (LENDING schema)

Phase 1 artifact of the modernization program. Profiled against Oracle Free 23
(`gvenzl/oracle-free:23-slim`, service `FREEPDB1`, schema owner `LENDING`) after
running `docker compose up -d && ./database/setup-db.sh`.

The per-column checksum queries below are codified in
[`database/checks/oracle_checksums.sql`](../database/checks/oracle_checksums.sql),
which emits a machine-readable CSV report. The current output is committed as
[`database/checks/baseline_oracle_checksums.csv`](../database/checks/baseline_oracle_checksums.csv)
and is the Oracle side of the Oracle → Postgres data-migration parity checks.

## Checksum conventions

| Column class | Metric name | Oracle expression |
|---|---|---|
| Row count | `ROW_COUNT` | `COUNT(*)` |
| Numeric (`NUMBER`) | `SUM` | `SUM(col)` |
| Text (`VARCHAR2`) | `SUM_ORA_HASH` | `SUM(ORA_HASH(col))` |
| Date (`DATE`) | `SUM_ORA_HASH_ISO` | `SUM(ORA_HASH(TO_CHAR(col,'YYYY-MM-DD"T"HH24:MI:SS')))` |

Notes for the Postgres side of the parity check:

- `ORA_HASH` is Oracle-specific. The Postgres comparator must either replicate
  `ORA_HASH` semantics or (recommended) query Oracle over a DB link / re-run
  this script against the frozen source at cutover, and compute the same
  `SUM(ORA_HASH(...))` values by round-tripping candidate rows — alternatively,
  switch both sides to a common hash (e.g. `STANDARD_HASH`/`md5` over the same
  canonical string) before cutover. The metric names in the CSV are stable so
  the comparator can dispatch per metric.
- `SUM` over `NULL`s follows SQL semantics (NULLs ignored); an all-NULL or
  empty table yields an empty `VALUE`.
- Dates are canonicalized to ISO-8601 (`YYYY-MM-DDTHH24:MI:SS`) before hashing,
  so the Postgres side must use the identical string rendering
  (`to_char(col, 'YYYY-MM-DD"T"HH24:MI:SS')`).
- All seed dates are literal `DATE '...'` values (no `SYSDATE` in seed data),
  so the committed baseline is deterministic for a fresh
  `setup-db.sh` install. Rows inserted through the app afterwards will change
  the checksums; regenerate the report at migration time against the frozen
  production snapshot.

## Table inventory & row counts

| Table | Rows | Purpose |
|---|---:|---|
| `BORROWER` | 8 | Commercial borrower master |
| `LOAN_APPLICATION` | 7 | Intake applications (eligibility inputs) |
| `LOAN` | 5 | Funded loans |
| `PAYMENT_SCHEDULE` | 372 | Amortization schedule rows (per loan/period) |
| `PAYMENT` | 5 | Posted payments (incl. late-fee history) |

## Column definitions & constraints

Legend: `N` = `NOT NULL`. Precision/scale shown as `NUMBER(p,s)`.

### BORROWER

| # | Column | Type | Null | Constraints / default |
|---|---|---|---|---|
| 1 | `BORROWER_ID` | `NUMBER(10)` | N | PK (`SYS_C008649`) |
| 2 | `LEGAL_NAME` | `VARCHAR2(200)` | N | |
| 3 | `TAX_ID` | `VARCHAR2(20)` | N | UNIQUE (`SYS_C008650`) |
| 4 | `CREDIT_SCORE` | `NUMBER(4)` | N | |
| 5 | `DEPOSIT_BALANCE` | `NUMBER(14,2)` | N | `DEFAULT 0` |
| 6 | `YEARS_IN_BUSINESS` | `NUMBER(3)` | N | `DEFAULT 0` |
| 7 | `CREATED_AT` | `DATE` | N | `DEFAULT SYSDATE` |

### LOAN_APPLICATION

| # | Column | Type | Null | Constraints / default |
|---|---|---|---|---|
| 1 | `APP_ID` | `NUMBER(10)` | N | PK (`SYS_C008659`) |
| 2 | `BORROWER_ID` | `NUMBER(10)` | N | FK → `BORROWER.BORROWER_ID` (`SYS_C008660`) |
| 3 | `PRODUCT_TYPE` | `VARCHAR2(10)` | N | CHECK `PRODUCT_TYPE IN ('TERM','LOC','EQUIP')` (`SYS_C008658`) |
| 4 | `AMOUNT` | `NUMBER(14,2)` | N | |
| 5 | `TERM_MONTHS` | `NUMBER(4)` | N | |
| 6 | `CREDIT_SCORE` | `NUMBER(4)` | N | |
| 7 | `DTI` | `NUMBER(6,4)` | Y | |
| 8 | `LTV` | `NUMBER(6,4)` | Y | |
| 9 | `STATUS` | `VARCHAR2(20)` | N | `DEFAULT 'SUBMITTED'` |
| 10 | `CREATED_AT` | `DATE` | N | `DEFAULT SYSDATE` |

Observed `STATUS` values in seed data: `FUNDED`, `DECLINED`, `SUBMITTED`
(no CHECK constraint — free-text; migration target should add an enum/check).

### LOAN

| # | Column | Type | Null | Constraints / default |
|---|---|---|---|---|
| 1 | `LOAN_ID` | `NUMBER(10)` | N | PK (`SYS_C008669`) |
| 2 | `APP_ID` | `NUMBER(10)` | Y | FK → `LOAN_APPLICATION.APP_ID` (`SYS_C008670`) |
| 3 | `BORROWER_ID` | `NUMBER(10)` | N | FK → `BORROWER.BORROWER_ID` (`SYS_C008671`) |
| 4 | `PRODUCT_TYPE` | `VARCHAR2(10)` | N | (no CHECK — unlike `LOAN_APPLICATION`) |
| 5 | `PRINCIPAL` | `NUMBER(14,2)` | N | |
| 6 | `ANNUAL_RATE` | `NUMBER(6,3)` | N | percent, e.g. `7.25` |
| 7 | `TERM_MONTHS` | `NUMBER(4)` | N | |
| 8 | `ORIG_FEE` | `NUMBER(12,2)` | N | |
| 9 | `FUNDED_DATE` | `DATE` | N | |
| 10 | `STATUS` | `VARCHAR2(20)` | N | `DEFAULT 'ACTIVE'` |

### PAYMENT_SCHEDULE

| # | Column | Type | Null | Constraints / default |
|---|---|---|---|---|
| 1 | `LOAN_ID` | `NUMBER(10)` | N | PK part 1; FK → `LOAN.LOAN_ID` (`SYS_C008680`) |
| 2 | `PERIOD_NO` | `NUMBER(4)` | N | PK part 2 |
| 3 | `DUE_DATE` | `DATE` | N | |
| 4 | `PAYMENT_AMT` | `NUMBER(12,2)` | N | |
| 5 | `INTEREST_AMT` | `NUMBER(12,2)` | N | |
| 6 | `PRINCIPAL_AMT` | `NUMBER(12,2)` | N | |
| 7 | `BALANCE_AFTER` | `NUMBER(14,2)` | N | |

Composite PK: `PK_PAYMENT_SCHEDULE (LOAN_ID, PERIOD_NO)` — the only named
constraint in the schema; all others are system-generated `SYS_C%` names.

### PAYMENT

| # | Column | Type | Null | Constraints / default |
|---|---|---|---|---|
| 1 | `PAYMENT_ID` | `NUMBER(10)` | N | PK (`SYS_C008687`) |
| 2 | `LOAN_ID` | `NUMBER(10)` | N | FK → `LOAN.LOAN_ID` (`SYS_C008688`) |
| 3 | `PERIOD_NO` | `NUMBER(4)` | N | (not FK-enforced against `PAYMENT_SCHEDULE`) |
| 4 | `PAID_DATE` | `DATE` | N | |
| 5 | `AMOUNT` | `NUMBER(12,2)` | N | |
| 6 | `DAYS_LATE` | `NUMBER(4)` | N | `DEFAULT 0` |
| 7 | `LATE_FEE` | `NUMBER(10,2)` | N | `DEFAULT 0` |

## Foreign keys

| Constraint | Child table (column) | Parent table (column) |
|---|---|---|
| `SYS_C008660` | `LOAN_APPLICATION(BORROWER_ID)` | `BORROWER(BORROWER_ID)` |
| `SYS_C008670` | `LOAN(APP_ID)` | `LOAN_APPLICATION(APP_ID)` |
| `SYS_C008671` | `LOAN(BORROWER_ID)` | `BORROWER(BORROWER_ID)` |
| `SYS_C008680` | `PAYMENT_SCHEDULE(LOAN_ID)` | `LOAN(LOAN_ID)` |
| `SYS_C008688` | `PAYMENT(LOAN_ID)` | `LOAN(LOAN_ID)` |

No `ON DELETE` actions defined (all default `NO ACTION`).
Gap: `PAYMENT(LOAN_ID, PERIOD_NO)` is not FK-constrained to
`PAYMENT_SCHEDULE(LOAN_ID, PERIOD_NO)`; only `LOAN_ID` is enforced.

## Indexes

| Index | Table | Uniqueness | Columns | Origin |
|---|---|---|---|---|
| `SYS_C008649` | `BORROWER` | UNIQUE | `BORROWER_ID` | PK |
| `SYS_C008650` | `BORROWER` | UNIQUE | `TAX_ID` | UNIQUE constraint |
| `SYS_C008659` | `LOAN_APPLICATION` | UNIQUE | `APP_ID` | PK |
| `IX_APP_BORROWER` | `LOAN_APPLICATION` | NONUNIQUE | `BORROWER_ID` | explicit |
| `SYS_C008669` | `LOAN` | UNIQUE | `LOAN_ID` | PK |
| `IX_LOAN_BORROWER` | `LOAN` | NONUNIQUE | `BORROWER_ID` | explicit |
| `PK_PAYMENT_SCHEDULE` | `PAYMENT_SCHEDULE` | UNIQUE | `LOAN_ID, PERIOD_NO` | PK |
| `SYS_C008687` | `PAYMENT` | UNIQUE | `PAYMENT_ID` | PK |
| `IX_PAYMENT_LOAN` | `PAYMENT` | NONUNIQUE | `LOAN_ID` | explicit |

## Sequences

| Sequence | Start with | Increment | Cache | Cycle | Notes |
|---|---:|---:|---:|---|---|
| `SEQ_LOAN_APPLICATION` | 1000 | 1 | 20 | N | seed rows use literal IDs 1–7 (below sequence range) |
| `SEQ_LOAN` | 5000 | 1 | 20 | N | seed rows use literal IDs 1–5 |
| `SEQ_PAYMENT` | 90000 | 1 | 20 | N | seed rows use literal IDs 90001–90005 — **overlaps sequence range**; first app-generated `PAYMENT_ID`s (90000+) can collide with seed rows |

Migration note: Postgres sequences/identity columns must be initialized above
`MAX(id)` per table, not at the Oracle `START WITH` values.

## PL/SQL package inventory

| Object | Type | Status |
|---|---|---|
| `PKG_LENDING` | PACKAGE | VALID |
| `PKG_LENDING` | PACKAGE BODY | VALID |

Source: `database/plsql/pkg_lending.sql`. Subprograms:

| Subprogram | Signature | Business rule |
|---|---|---|
| `CALC_LATE_FEE` | `(p_payment_amt NUMBER, p_days_late NUMBER) RETURN NUMBER` | 10-day grace period; then 5% of payment, min $25, cap $150 (per 2013 servicing agreement) |
| `GET_PAYOFF_AMOUNT` | `(p_loan_id NUMBER, p_as_of DATE) RETURN NUMBER` | Payoff = remaining principal + accrued simple interest (actual/365) since last due date + unpaid late fees |

Both functions are called from the WinForms client via `src/LendingDesk/Data/OracleDb.cs`
(stored-proc calls); their logic must be re-implemented in the .NET 8 service
layer and verified against the parity corpus (`tools/ParityCorpusGenerator`).

No triggers, views, materialized views, or standalone procedures/functions
exist in the schema (verified via `USER_OBJECTS`).

## Baseline checksum report

Current values (fresh `setup-db.sh` install) are committed at
`database/checks/baseline_oracle_checksums.csv`. Regenerate with:

```bash
docker exec -i lending-oracle sqlplus -s lending/lending_pw_2014@//localhost:1521/FREEPDB1 \
  @/database/checks/oracle_checksums.sql | tr -d '\r' | sed '/^$/d' \
  > database/checks/baseline_oracle_checksums.csv
```
