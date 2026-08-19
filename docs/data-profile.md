# Data profile — LENDING schema (Oracle system of record)

Phase 1C deliverable of the legacy-to-modern migration program.

Everything below was read from the **live Oracle data dictionary** of a freshly
initialized database (`docker compose up -d && ./database/setup-db.sh`), not from
`database/schema.sql`. The dictionary queries are committed as
[`database/checks/profile-dictionary.sql`](../database/checks/profile-dictionary.sql)
so this document can be regenerated and re-verified:

```bash
docker exec -i lending-oracle sqlplus -s \
  lending/lending_pw_2014@//localhost:1521/FREEPDB1 \
  @/database/checks/profile-dictionary.sql
```

- Server: `gvenzl/oracle-free:23-slim` (Oracle Database 23ai Free), PDB `FREEPDB1`
- Schema owner: `LENDING`
- Objects: 5 tables, 3 sequences, 9 indexes, 1 PL/SQL package (`PKG_LENDING`),
  **0 triggers**, **0 views**, **0 identity columns**, **0 materialized views**

---

## 1. Inventory

| Object | Type | Notes |
|---|---|---|
| `BORROWER` | table | 7 columns, 8 rows |
| `LOAN_APPLICATION` | table | 10 columns, 7 rows |
| `LOAN` | table | 10 columns, 5 rows |
| `PAYMENT_SCHEDULE` | table | 7 columns, 372 rows |
| `PAYMENT` | table | 7 columns, 5 rows |
| `SEQ_LOAN_APPLICATION` | sequence | last_number 1000 |
| `SEQ_LOAN` | sequence | last_number 5000 |
| `SEQ_PAYMENT` | sequence | last_number 90000 |
| `PKG_LENDING` | package + body | `VALID`; late-fee and payoff business rules live here |

All tables are heap-organized, non-partitioned, `LOGGING`, in tablespace
`USERS`. Optimizer statistics have never been gathered
(`USER_TABLES.NUM_ROWS` is `NULL` for every table) — so **every row count in
this document and in the baseline is an actual `COUNT(*)`**, never a statistic.

---

## 2. Tables and columns

Types, lengths, precision/scale, nullability and defaults are exactly as
reported by `USER_TAB_COLUMNS` / `USER_TAB_COLS`. `CHAR_USED = B` means the
`VARCHAR2` length is measured in **bytes** (Oracle `BYTE` semantics), which is
the default for this database.

### 2.1 `BORROWER` — 8 rows

| # | Column | Type | Precision, scale | Nullable | Default |
|---|---|---|---|---|---|
| 1 | `BORROWER_ID` | `NUMBER` | 10, 0 | NO | — |
| 2 | `LEGAL_NAME` | `VARCHAR2(200 BYTE)` | — | NO | — |
| 3 | `TAX_ID` | `VARCHAR2(20 BYTE)` | — | NO | — |
| 4 | `CREDIT_SCORE` | `NUMBER` | 4, 0 | NO | — |
| 5 | `DEPOSIT_BALANCE` | `NUMBER` | 14, 2 | NO | `0` |
| 6 | `YEARS_IN_BUSINESS` | `NUMBER` | 3, 0 | NO | `0` |
| 7 | `CREATED_AT` | `DATE` | — | NO | `SYSDATE` |

### 2.2 `LOAN_APPLICATION` — 7 rows

| # | Column | Type | Precision, scale | Nullable | Default |
|---|---|---|---|---|---|
| 1 | `APP_ID` | `NUMBER` | 10, 0 | NO | — |
| 2 | `BORROWER_ID` | `NUMBER` | 10, 0 | NO | — |
| 3 | `PRODUCT_TYPE` | `VARCHAR2(10 BYTE)` | — | NO | — |
| 4 | `AMOUNT` | `NUMBER` | 14, 2 | NO | — |
| 5 | `TERM_MONTHS` | `NUMBER` | 4, 0 | NO | — |
| 6 | `CREDIT_SCORE` | `NUMBER` | 4, 0 | NO | — |
| 7 | `DTI` | `NUMBER` | 6, 4 | **YES** | — |
| 8 | `LTV` | `NUMBER` | 6, 4 | **YES** | — |
| 9 | `STATUS` | `VARCHAR2(20 BYTE)` | — | NO | `'SUBMITTED'` |
| 10 | `CREATED_AT` | `DATE` | — | NO | `SYSDATE` |

### 2.3 `LOAN` — 5 rows

| # | Column | Type | Precision, scale | Nullable | Default |
|---|---|---|---|---|---|
| 1 | `LOAN_ID` | `NUMBER` | 10, 0 | NO | — |
| 2 | `APP_ID` | `NUMBER` | 10, 0 | **YES** | — |
| 3 | `BORROWER_ID` | `NUMBER` | 10, 0 | NO | — |
| 4 | `PRODUCT_TYPE` | `VARCHAR2(10 BYTE)` | — | NO | — |
| 5 | `PRINCIPAL` | `NUMBER` | 14, 2 | NO | — |
| 6 | `ANNUAL_RATE` | `NUMBER` | 6, 3 | NO | — |
| 7 | `TERM_MONTHS` | `NUMBER` | 4, 0 | NO | — |
| 8 | `ORIG_FEE` | `NUMBER` | 12, 2 | NO | — |
| 9 | `FUNDED_DATE` | `DATE` | — | NO | — |
| 10 | `STATUS` | `VARCHAR2(20 BYTE)` | — | NO | `'ACTIVE'` |

### 2.4 `PAYMENT_SCHEDULE` — 372 rows

| # | Column | Type | Precision, scale | Nullable | Default |
|---|---|---|---|---|---|
| 1 | `LOAN_ID` | `NUMBER` | 10, 0 | NO | — |
| 2 | `PERIOD_NO` | `NUMBER` | 4, 0 | NO | — |
| 3 | `DUE_DATE` | `DATE` | — | NO | — |
| 4 | `PAYMENT_AMT` | `NUMBER` | 12, 2 | NO | — |
| 5 | `INTEREST_AMT` | `NUMBER` | 12, 2 | NO | — |
| 6 | `PRINCIPAL_AMT` | `NUMBER` | 12, 2 | NO | — |
| 7 | `BALANCE_AFTER` | `NUMBER` | 14, 2 | NO | — |

### 2.5 `PAYMENT` — 5 rows

| # | Column | Type | Precision, scale | Nullable | Default |
|---|---|---|---|---|---|
| 1 | `PAYMENT_ID` | `NUMBER` | 10, 0 | NO | — |
| 2 | `LOAN_ID` | `NUMBER` | 10, 0 | NO | — |
| 3 | `PERIOD_NO` | `NUMBER` | 4, 0 | NO | — |
| 4 | `PAID_DATE` | `DATE` | — | NO | — |
| 5 | `AMOUNT` | `NUMBER` | 12, 2 | NO | — |
| 6 | `DAYS_LATE` | `NUMBER` | 4, 0 | NO | `0` |
| 7 | `LATE_FEE` | `NUMBER` | 10, 2 | NO | `0` |

---

## 3. Constraints

Every constraint is `ENABLED`, `VALIDATED`, `NOT DEFERRABLE`; every foreign key
has delete rule `NO ACTION`. Constraint names shown as `SYS_Cnnnnnnn` are
**system-generated and not stable** — they differ on every fresh
`setup-db.sh` run because Oracle allocates them from a global counter. Only
`PK_PAYMENT_SCHEDULE` is explicitly named in `schema.sql`. The names below come
from one concrete run and must not be treated as identifiers to migrate;
migrate the *semantics* and name the Postgres constraints explicitly.

### 3.1 Primary keys

| Table | Constraint | Columns |
|---|---|---|
| `BORROWER` | `SYS_C…` (system-named) | `BORROWER_ID` |
| `LOAN_APPLICATION` | `SYS_C…` | `APP_ID` |
| `LOAN` | `SYS_C…` | `LOAN_ID` |
| `PAYMENT` | `SYS_C…` | `PAYMENT_ID` |
| `PAYMENT_SCHEDULE` | `PK_PAYMENT_SCHEDULE` | `LOAN_ID`, `PERIOD_NO` (composite) |

### 3.2 Unique constraints

| Table | Columns | Backing index |
|---|---|---|
| `BORROWER` | `TAX_ID` | unique index, auto-created |

### 3.3 Foreign keys

| Child table | Column(s) | Parent | Delete rule |
|---|---|---|---|
| `LOAN_APPLICATION` | `BORROWER_ID` | `BORROWER(BORROWER_ID)` | `NO ACTION` |
| `LOAN` | `APP_ID` | `LOAN_APPLICATION(APP_ID)` | `NO ACTION` |
| `LOAN` | `BORROWER_ID` | `BORROWER(BORROWER_ID)` | `NO ACTION` |
| `PAYMENT_SCHEDULE` | `LOAN_ID` | `LOAN(LOAN_ID)` | `NO ACTION` |
| `PAYMENT` | `LOAN_ID` | `LOAN(LOAN_ID)` | `NO ACTION` |

`PAYMENT.(LOAN_ID, PERIOD_NO)` is **not** a foreign key to
`PAYMENT_SCHEDULE.(LOAN_ID, PERIOD_NO)`, even though the application treats a
payment as belonging to a scheduled period. Nothing in the database prevents a
payment against a non-existent period; the migration should decide deliberately
whether to add that FK (a behavior change) or preserve the gap.

### 3.4 Check constraints

Oracle materializes each `NOT NULL` as a check constraint
(`"COL" IS NOT NULL`); those are omitted here since section 2 lists nullability.
The only *business* check constraint is:

| Table | Constraint | Condition |
|---|---|---|
| `LOAN_APPLICATION` | `SYS_C…` | `PRODUCT_TYPE IN ('TERM','LOC','EQUIP')` |

Note the asymmetry: `LOAN.PRODUCT_TYPE` has **no** such check, and neither
`STATUS` column is constrained to a value list, although the application only
writes `SUBMITTED` / `APPROVED` / `DECLINED` / `FUNDED` (applications) and
`ACTIVE` (loans).

---

## 4. Indexes

| Table | Index | Type | Uniqueness | Columns | Origin |
|---|---|---|---|---|---|
| `BORROWER` | `SYS_C…` | NORMAL (B-tree) | UNIQUE | `BORROWER_ID` ASC | PK |
| `BORROWER` | `SYS_C…` | NORMAL | UNIQUE | `TAX_ID` ASC | UNIQUE constraint |
| `LOAN_APPLICATION` | `SYS_C…` | NORMAL | UNIQUE | `APP_ID` ASC | PK |
| `LOAN_APPLICATION` | `IX_APP_BORROWER` | NORMAL | NONUNIQUE | `BORROWER_ID` ASC | explicit |
| `LOAN` | `SYS_C…` | NORMAL | UNIQUE | `LOAN_ID` ASC | PK |
| `LOAN` | `IX_LOAN_BORROWER` | NORMAL | NONUNIQUE | `BORROWER_ID` ASC | explicit |
| `PAYMENT` | `SYS_C…` | NORMAL | UNIQUE | `PAYMENT_ID` ASC | PK |
| `PAYMENT` | `IX_PAYMENT_LOAN` | NORMAL | NONUNIQUE | `LOAN_ID` ASC | explicit |
| `PAYMENT_SCHEDULE` | `PK_PAYMENT_SCHEDULE` | NORMAL | UNIQUE | `LOAN_ID` ASC, `PERIOD_NO` ASC | PK |

There is **no** index on `LOAN.APP_ID` even though it carries a foreign key —
worth noting for the Postgres schema, where an unindexed FK has the same
parent-side locking/plan implications.

---

## 5. Sequences

| Sequence | Min | Max | Increment | Cycle | Order | Cache | `LAST_NUMBER` (fresh DB) |
|---|---|---|---|---|---|---|---|
| `SEQ_LOAN_APPLICATION` | 1 | 10^28−1 | 1 | N | N | 20 | 1000 |
| `SEQ_LOAN` | 1 | 10^28−1 | 1 | N | N | 20 | 5000 |
| `SEQ_PAYMENT` | 1 | 10^28−1 | 1 | N | N | 20 | 90000 |

The sequences are **not** wired to the tables: no identity columns, no triggers.
The application calls `.NEXTVAL` explicitly from C# (`Data/OracleDb.cs`) when
inserting. Seed data uses hard-coded keys (`BORROWER_ID` 1–8, `APP_ID` 1–7,
`LOAN_ID` 1–5, `PAYMENT_ID` 90001–90005), which **overlap the sequence ranges**
for applications (`APP_ID` 1–7 vs. sequence start 1000 — no collision) but sit
just *below* `SEQ_PAYMENT`'s start of 90000 while `PAYMENT_ID` values 90001–90005
are **above** it. A migration that leaves `SEQ_PAYMENT` at 90000 will therefore
generate a duplicate key on the first insert. Set every migrated sequence to
`max(pk) + 1`, not to the Oracle `LAST_NUMBER`.

`USER_SEQUENCES.LAST_NUMBER` is also not a clean "current value": with
`CACHE 20`, Oracle advances `LAST_NUMBER` by the cache size on the first
`NEXTVAL` and after any instance restart, so cached-but-unused values are lost.
Never treat it as an exact count of issued keys.

---

## 6. Triggers, views, PL/SQL

- **Triggers: none.** `USER_TRIGGERS` is empty. All defaulting happens through
  column defaults; all key generation happens in C#.
- **Views: none.**
- **PL/SQL:** package `PKG_LENDING` (spec + body, both `VALID`), holding the
  servicing rules (late fee: grace period / percent / minimum / cap; payoff
  quote: accrued interest + fees). This is *business logic inside the database* —
  it is not part of the data baseline, but Phase 2 must decide whether it moves
  to the .NET service layer or is ported to PL/pgSQL. The parity corpus under
  `parity/golden/` is the behavioral contract for it.

---

## 7. Data characteristics (fresh seeded database)

| Table | Rows | Notes |
|---|---|---|
| `BORROWER` | 8 | `BORROWER_ID` 1–8, `TAX_ID` all distinct, format `84-nnnnnnn` |
| `LOAN_APPLICATION` | 7 | statuses: `FUNDED` ×5, `DECLINED` ×1, `SUBMITTED` ×1; products: `TERM` ×4, `EQUIP` ×2, `LOC` ×1 |
| `LOAN` | 5 | all `ACTIVE`; every `APP_ID` populated (no NULLs) despite the column being nullable |
| `PAYMENT_SCHEDULE` | 372 | one row per amortization period of loans 1–5 (84 + 60 + 120 + 36 + 72 = 372) |
| `PAYMENT` | 5 | loan 2 has the late-fee cases (`DAYS_LATE` 3/14/1, one `LATE_FEE` = 150.00) |

- **No NULLs anywhere in the seed data**, including the three nullable columns
  (`LOAN.APP_ID`, `LOAN_APPLICATION.DTI`, `LOAN_APPLICATION.LTV`). The NULL
  handling of the checksum projections is therefore exercised by *shape* only,
  not by real data — Phase 2 should re-verify NULL rendering if production
  extracts contain NULLs.
- **Every `DATE` value is midnight-truncated** (no time component anywhere).
  That is a property of the seed data, not of the schema: the `SYSDATE` defaults
  on both `CREATED_AT` columns *do* carry a time-of-day, so any row inserted by
  the running application will have one.
- Date ranges: `BORROWER.CREATED_AT` 2008-02-25 … 2020-09-17;
  `LOAN_APPLICATION.CREATED_AT` 2020-08-03 … 2024-01-22;
  `LOAN.FUNDED_DATE` 2020-08-20 … 2023-03-10;
  `PAYMENT.PAID_DATE` 2021-06-01 … 2022-05-02;
  `PAYMENT_SCHEDULE.DUE_DATE` 2020-09-20 … 2030-08-20.

---

## 8. Oracle-specific semantics that need care in Postgres

| # | Oracle behavior | Risk | Recommended handling |
|---|---|---|---|
| 1 | **`NUMBER(p,s)`** is a decimal float with explicit precision/scale; arithmetic and `ROUND` are decimal, never binary. | Mapping money to `double precision`/`float8` silently changes results (the amortization schedule is built with per-period `ROUND(x,2)`). | Map `NUMBER(p,s)` → `numeric(p,s)` one-for-one (`NUMBER(14,2)`→`numeric(14,2)`, `NUMBER(6,4)`→`numeric(6,4)`, `NUMBER(6,3)`→`numeric(6,3)`). Never `float`/`real`. |
| 2 | **`NUMBER(p,0)`** integer keys. | `int4` overflows at 2.1e9 while `NUMBER(10,0)` allows 9,999,999,999. | Use `numeric(10,0)` for exactness, or `bigint` if the wider range is acceptable — but not `integer`. |
| 3 | **Rounding mode.** Oracle `ROUND` is half-away-from-zero. Postgres `round(numeric)` is also half-away-from-zero, but `round(double precision)` is half-to-even. | Silent one-cent drift in interest/fee math. | Keep every money column and intermediate `numeric`; the baseline's `SUM_ROUND2` checks catch exactly this class of drift. |
| 4 | **`DATE` is a date *and* time** (second resolution, no fractional seconds, no time zone). It is **not** a Postgres `date`. | Mapping to `date` truncates the time part written by the `SYSDATE` defaults; mapping to `timestamptz` invents a time zone. | Map `DATE` → `timestamp(0)` (without time zone). Reserve `timestamptz` for genuinely new columns. |
| 5 | **`SYSDATE` defaults.** `BORROWER.CREATED_AT` and `LOAN_APPLICATION.CREATED_AT` default to `SYSDATE` (server local date+time). | `now()`/`current_timestamp` in Postgres is `timestamptz` with microseconds and is the *transaction* timestamp. | Use `DEFAULT localtimestamp(0)` (or `date_trunc('second', localtimestamp)`) to keep second resolution and no zone. Note that seeded rows never exercise these defaults, so re-seeding stays deterministic. |
| 6 | **Empty string IS NULL.** In Oracle `''` and `NULL` are indistinguishable for `VARCHAR2`; `'' IS NULL` is true. | A migration that loads an empty string into a `NOT NULL` Postgres `varchar` will *succeed* where Oracle would have raised, and any `col IS NULL` logic flips. Round-tripping through CSV is the usual culprit (`,,` → `''` in Postgres, `NULL` in Oracle). | Convert `''` → `NULL` on load (`NULLIF(col,'')`) for every text column, and re-run the baseline: the projections render both Oracle `NULL` and Oracle `''` as `\N`, so a Postgres `''` produces a different hash and the check fails loudly. |
| 7 | **`VARCHAR2(n BYTE)`** — all text columns here are byte-semantics (`CHAR_USED='B'`). | Postgres `varchar(n)` counts *characters*. Multi-byte data that Oracle rejects at 200 bytes is accepted by `varchar(200)`. | Acceptable (strictly more permissive), but document it: if byte-exact rejection matters, add a `CHECK (octet_length(col) <= n)`. |
| 8 | **Trailing-space semantics.** `VARCHAR2` comparison is non-padded, and no `CHAR` columns exist here. | None today. | Do not introduce `char(n)` in the Postgres schema; `varchar`/`text` only. |
| 9 | **Identifier case-folding.** Unquoted Oracle identifiers fold to **UPPER**; unquoted Postgres identifiers fold to **lower**. | ADO.NET code reads columns by name (`rdr["PRINCIPAL"]`); ORMs and hand-written SQL that quote `"PRINCIPAL"` will fail against a Postgres column named `principal`. | Create the Postgres objects unquoted (→ lower case) and never quote identifiers in SQL, so both sides work case-insensitively. Do not create quoted upper-case columns to "preserve" the Oracle names. The checksum scripts follow this rule: Oracle SQL uses bare upper case, Postgres SQL bare lower case, and both emit the *labels* in upper case so reports diff cleanly. |
| 10 | **Sequences are decoupled** from tables (no identity, no trigger); `.NEXTVAL` is issued from C#. | Blindly converting to `GENERATED BY DEFAULT AS IDENTITY` changes insert behavior; keeping bare sequences but reusing Oracle's `LAST_NUMBER` collides with seeded `PAYMENT_ID`s (see §5). | Either keep explicit sequences (`nextval('seq_payment')` from the service layer) or move to identity — but decide once, and in both cases `setval` to `max(pk)`. |
| 11 | **`SYS_C…` constraint/index names** are generated per-run. | "Diffing the schemas" by name produces noise; migration scripts that reference them break. | Name every Postgres constraint and index explicitly; compare structure, not names. |
| 12 | **No `NOT NULL` on `LOAN.APP_ID`, no FK from `PAYMENT` to `PAYMENT_SCHEDULE`, no `CHECK` on `LOAN.PRODUCT_TYPE` or either `STATUS`.** | Tightening these during migration is a *behavior change* that can reject data the legacy app accepts. | Migrate the constraint set as-is in Phase 2; propose tightening separately, backed by a data-quality check. |
| 13 | **`ORDER BY` collation.** Oracle sorts with `NLS_SORT`; Postgres with the database collation (often `en_US.UTF-8`, which ignores case/punctuation differently). | Any order-dependent verification (e.g. concatenating rows in sorted order) can differ even when the data is identical. | The baseline is deliberately **order-independent** (see §9). Where ordering is needed, use `COLLATE "C"` in Postgres against Oracle's `NLS_SORT=BINARY`. |
| 14 | **Numeric/date rendering is NLS-dependent** (`NLS_NUMERIC_CHARACTERS` may use `,` as the decimal separator, `NLS_DATE_FORMAT` varies by session). | The same data renders as different strings, so hashes diverge for environmental reasons. | Both check scripts pin the session (`ALTER SESSION SET NLS_…` / `SET lc_numeric='C'`) and format every value with an explicit model instead of relying on defaults. |

---

## 9. Checksum baseline (`database/checks/`)

```
database/checks/
  profile-dictionary.sql   read-only dictionary dump used to produce this document
  checks-oracle.sql        the baseline queries (Oracle)
  checks-postgres.sql      the same checks, expressed for Postgres
  run-checks.sh            runner: executes checks-oracle.sql, writes a report
  baseline-oracle.txt      committed baseline report (the artifact to verify against)
```

Run it with:

```bash
docker compose up -d && ./database/setup-db.sh     # if not already up
./database/checks/run-checks.sh                    # -> database/checks/baseline-oracle.txt
./database/checks/run-checks.sh /tmp/rerun.txt     # -> compare
cmp database/checks/baseline-oracle.txt /tmp/rerun.txt
```

### 9.1 What is checked

Every line has the form `CHECK|<TABLE>|<KIND>|<COLUMN>|<VALUE>`:

| Kind | Scope | Meaning |
|---|---|---|
| `ROW_COUNT` | per table | actual `COUNT(*)` |
| `SUM` | per numeric column | `SUM(col)` |
| `SUM_ROUND2` | per numeric column | `SUM(ROUND(col, 2))` — catches scale/rounding drift that `SUM` alone can hide |
| `NULL_COUNT` | per numeric column | `COUNT(*) - COUNT(col)` |
| `TEXT_HASH` | per text column | order-independent aggregate hash of the column |
| `DATE_HASH` | per date column | order-independent aggregate hash of `TO_CHAR(col, 'YYYY-MM-DD HH24:MI:SS')` |
| `DATE_MIN` / `DATE_MAX` | `PAYMENT_SCHEDULE.DUE_DATE` | human-readable range anchor (a hash mismatch alone tells you nothing about *where*) |
| `ROW_HASH` | per table | order-independent aggregate hash of the full canonical row projection — the strongest single check |
| `SEQ_LAST_NUMBER` | per sequence | sequence high-water mark |

### 9.2 Why it is deterministic and order-independent

- The aggregate hash is `SUM(hash(row))`, and addition is commutative, so no
  `ORDER BY` over data rows is needed and physical row order cannot affect the
  result. (A concatenate-then-hash design would depend on order *and* on
  collation — see §8 #13.)
- Every value is rendered to a string with an **explicit** format model before
  hashing:
  - numerics → `FM99999999999999999990.000000` (fixed 6 decimals, no padding, so
    `450000` and `450000.00` render identically);
  - dates → `YYYY-MM-DD HH24:MI:SS`;
  - `NULL` (and, in Oracle, the empty string) → `\N`;
  - columns joined with `|` in `COLUMN_ID` order.
- Sessions pin NLS/locale settings, so the client environment cannot change the
  rendering.
- The report contains **no timestamp, hostname, or run counter**, and the runner
  strips trailing whitespace and blank lines from `sqlplus`. Result: byte-identical
  output across runs.
- Output lines are sorted inside each section, so even a change in how the
  database returns rows cannot reorder the report. The Postgres side sorts with
  `ORDER BY line COLLATE "C"` to match Oracle's `NLS_SORT=BINARY`; the default
  `en_US.UTF-8` collation orders `_` against `|` differently and would shuffle
  the `SUM` / `SUM_ROUND2` and `PAYMENT` / `PAYMENT_SCHEDULE` lines.

### 9.3 Reproducibility evidence

`database/checks/baseline-oracle.txt` was produced from a database rebuilt from
scratch (`docker compose down -v && docker compose up -d && ./database/setup-db.sh`)
and the runner was then executed three times; all three outputs are
byte-identical (`cmp` clean, same `md5sum`), and they match the run taken before
the rebuild. Determinism holds because all seeded dates are explicit literals —
none of the `SYSDATE` defaults are exercised by the seed scripts.

### 9.4 Check-to-Postgres mapping

`checks-postgres.sql` emits the *same labels* and the *same value strings*, so
verification after migration is a plain `diff`:

```bash
psql -qAt -f database/checks/checks-postgres.sql lending \
  | sed -e 's/[[:space:]]*$//' -e '/^$/d' > /tmp/baseline-postgres.txt
diff database/checks/baseline-oracle.txt /tmp/baseline-postgres.txt   # must be empty
```

`-q` is required: without it psql interleaves `SET` command tags into the report.
The `sed` is the same normalization `run-checks.sh` applies to the Oracle side.

| Concern | Oracle | Postgres |
|---|---|---|
| Row count | `TO_CHAR(COUNT(*), 'FM99999999990')` | `count(*)::text` |
| Numeric sum | `SUM(col)` on `NUMBER(p,s)` | `sum(col)` on `numeric(p,s)` — exact decimal on both sides |
| Rounded sum | `SUM(ROUND(col, 2))` | `sum(round(col, 2))` — identical because both operands are `numeric` (half-away-from-zero); would diverge for `double precision` |
| NULL count | `COUNT(*) - COUNT(col)` | `count(*) - count(col)` |
| Numeric → string | `TO_CHAR(n, 'FM99999999999999999990.000000')` | `to_char(n, 'FM99999999999999999990.000000')` (same format model; `SET lc_numeric='C'` pins the decimal separator) |
| Date → string | `TO_CHAR(d, 'YYYY-MM-DD HH24:MI:SS')` | `to_char(d, 'YYYY-MM-DD HH24:MI:SS')` on `timestamp(0)` |
| NULL placeholder | `NVL(x, '\N')` | `coalesce(x, '\N')` (plus `NULLIF(col,'')` on load — §8 #6) |
| MD5 digest | `STANDARD_HASH(s, 'MD5')` → 32 hex chars, upper case | `md5(s)` → 32 hex chars, lower case; only the first 8 are used and they are parsed as a hex *number*, so case is irrelevant |
| Hex → integer | `TO_NUMBER(SUBSTR(h, 1, 8), 'XXXXXXXX')` | `('x' \|\| lpad(substr(h, 1, 8), 16, '0'))::bit(64)::bigint` — left-padding to 64 bits keeps the value **unsigned** (a bare `::bit(32)::bigint` sign-extends and yields negatives for digests ≥ `0x80000000`) |
| Aggregate hash | `SUM(TO_NUMBER(...))` | `sum(...)` — order-independent on both sides |
| Sequence value | `USER_SEQUENCES.LAST_NUMBER` | `pg_sequences.last_value`, falling back to `start_value` when the sequence has never been called (Oracle reports the start value in that state) |
| Identifier case | bare upper case (`BORROWER`) | bare lower case (`borrower`); the emitted *labels* stay upper case on both sides |

### 9.5 Cross-check evidence (Oracle vs. Postgres)

The Postgres script is not theoretical. The seeded Oracle data was exported and
loaded into a scratch PostgreSQL 16 database with the mappings from §8
(`numeric(p,s)`, `timestamp(0)`, lower-case unquoted identifiers), then
`checks-postgres.sql` was run against it. The result is byte-identical to the
committed Oracle baseline — same 126 lines, same `md5sum`, empty `diff`. So the
query shapes, the format models, the MD5-derived aggregate and the line ordering
are confirmed equivalent across both engines, not merely intended to be.

Row-count, sum and null-count lines are expected to match exactly. Hash lines
match only if the Postgres load preserved values *and* the empty-string and
timestamp-precision rules above were respected — which is the point: those are
precisely the migration mistakes a row count would not catch.
