# Data checksum baseline (Oracle system of record)

This directory is the **verification contract** for the Oracle → Postgres data
migration. `baseline.json` records what the Oracle system of record contains
today; after the migration, the same algorithm re-implemented on Postgres must
produce a byte-identical `tables` section.

| File | Purpose |
| --- | --- |
| `checksums.sql` | Read-only Oracle script; emits the raw metric lines. |
| `to-json.py` | Turns those lines into canonical JSON (fixed key order, no run metadata). |
| `run-checksums.sh` | Runs both against the `lending-oracle` container. |
| `baseline.json` | Committed baseline for the seeded database. |

## Running

```bash
docker compose up -d && ./database/setup-db.sh   # from the repo root
bash database/checks/run-checksums.sh            # rewrite baseline.json
bash database/checks/run-checksums.sh --check    # verify without writing
bash database/checks/run-checksums.sh --stdout   # print JSON only
```

Overridable env vars: `LENDING_ORACLE_CONTAINER` (default `lending-oracle`),
`LENDING_ORACLE_CONNECT` (default `lending/lending_pw_2014@//localhost:1521/FREEPDB1`).

`run-checksums.sh` never writes to the database; `checksums.sql` contains only
`SELECT`s and `ALTER SESSION` statements.

## Metrics

Per table (`BORROWER`, `LOAN_APPLICATION`, `LOAN`, `PAYMENT_SCHEDULE`, `PAYMENT`):

* `row_count` — `COUNT(*)`.
* `column_sums` — `SUM()` of every numeric column, formatted as a decimal
  string at the column's declared scale (see *Numeric formatting*). Stored as
  strings, never JSON numbers, so no IEEE-754 rounding can creep in.
* `table_hash` — SHA-256 fold over all rows in primary-key order (the main
  content check; sensitive to ordering, so it also catches a wrong PK).
* `row_hash_sum` — order-independent cross-check: sum of the first 60 bits of
  each row hash. If `table_hash` differs but `row_hash_sum` matches, the data
  is identical and only the row order differs.

Plus `sequences`: `last_number`, `increment_by`, `min_value`, `max_value`,
`cycle`, `cache_size` from `USER_SEQUENCES`.

## Algorithm (`algorithm_version = 1`)

A Postgres implementation must follow these rules exactly.

### 1. Canonical row encoding

Each row is encoded as a single text string: every column of the table, in
**declared column order** (`ALL_TAB_COLUMNS.COLUMN_ID`), joined with the single
character **U+001F** (ASCII 31, UNIT SEPARATOR). No separator is added at the
start or the end; there is no trailing newline. The exact per-table column
order is spelled out in `checksums.sql`.

Example (`BORROWER`, row 1, `␟` = U+001F):

```
1␟ACME INDUSTRIAL SUPPLY LLC␟84-1234567␟742␟310000.00␟12␟2012-03-14 00:00:00
```

The separator is safe because no seeded text value contains a control
character. If a future value ever does, bump `algorithm_version`.

### 2. NULL handling

A NULL column is encoded as the two-character ASCII literal `\N`
(backslash, capital N) — never as an empty string, so `NULL` and `''` stay
distinguishable. This applies to `LOAN.APP_ID`, `LOAN_APPLICATION.DTI` and
`LOAN_APPLICATION.LTV` (the only nullable columns today). A `SUM()` over an
all-NULL column is likewise emitted as `\N`, not `0`.

Note that Oracle treats `''` as NULL; Postgres does not. Any Postgres row that
stores an empty string where Oracle stored NULL will produce a different hash —
which is exactly the intent.

### 3. Numeric formatting

Numbers are rendered with a fixed number of decimals equal to the column's
**declared scale**, with no thousands separator, no exponent, no padding, and
no leading `+`:

| Declared type | Format | Example |
| --- | --- | --- |
| `NUMBER(p,0)` | integer digits only | `742` |
| `NUMBER(14,2)` / `NUMBER(12,2)` / `NUMBER(10,2)` | 2 decimals, always present | `310000.00`, `0.00` |
| `NUMBER(6,3)` | 3 decimals | `7.250` |
| `NUMBER(6,4)` | 4 decimals | `0.3120` |

Trailing zeros are therefore **significant and always written** — `7.25` must
be rendered `7.250` for `ANNUAL_RATE`. Values below 1 keep the leading zero
(`0.3120`, not `.3120`). Negative values are prefixed with `-` and there are no
parentheses or trailing signs; the seeded data contains no negatives. The
decimal separator is always `.`: `checksums.sql` pins
`NLS_NUMERIC_CHARACTERS='.,'` so a session with a comma decimal mark cannot
change the output. On Postgres, `to_char(v, 'FM...')` is fragile for this;
prefer `trim(to_char(v, 'FM999...990.00'))` only after setting `lc_numeric`, or
simply cast: `numeric(14,2)::text` already yields `310000.00`.

Sums use the same scale as the column, with enough integer digits to hold the
total (see `checksums.sql`).

### 4. Date formatting

Oracle `DATE` carries a time component, so dates are rendered with
`YYYY-MM-DD HH24:MI:SS` — e.g. `2012-03-14 00:00:00`. Every seeded date has a
zero time-of-day, but the format keeps a non-zero time from silently hashing
the same. In Postgres the corresponding column is `timestamp(0)` and the
encoding is `to_char(v, 'YYYY-MM-DD HH24:MI:SS')`. Do **not** use
`timestamptz`: a session time zone would shift the rendered value.

### 5. Text and collation

Text columns are emitted verbatim; no trimming, no case folding, no Unicode
normalisation. The database character set is `AL32UTF8`, so the bytes hashed
are UTF-8. Postgres must use a UTF-8 database and hash UTF-8 bytes.

Collation never affects the result: every `ORDER BY` in `checksums.sql` uses
numeric primary-key columns only (`BORROWER_ID`, `APP_ID`, `LOAN_ID`,
`(LOAN_ID, PERIOD_NO)`, `PAYMENT_ID`), so no text comparison is involved and
`NLS_SORT`/`lc_collate` differences cannot reorder rows. `checksums.sql` still
pins `NLS_SORT=BINARY` and `NLS_COMP=BINARY` defensively.

### 6. Hashing and folding

```
row_hash_i = lowercase_hex( SHA256( utf8_bytes( canonical_row_i ) ) )

fold_0     = "0000000000000000000000000000000000000000000000000000000000000000"   (64 ASCII '0')
fold_i     = lowercase_hex( SHA256( utf8_bytes( fold_{i-1} || row_hash_i ) ) )
table_hash = fold_n                                    -- n = row count, rows in PK order

row_hash_sum = Σ  to_integer_base16( first 15 hex chars of row_hash_i )
```

`table_hash` of an empty table is the seed itself (64 zeros) and
`row_hash_sum` is `0`. The fold concatenates the two 64-character hex strings
as ASCII text (not as raw bytes) before hashing.

Oracle computes this with `STANDARD_HASH(..., 'SHA256')`, whose output is
upper-case hex and is lower-cased before folding.

Reference Postgres implementation (`BORROWER`); a fold is inherently
sequential, so use a recursive CTE or a small PL/pgSQL loop over the PK-ordered
rows:

```sql
WITH RECURSIVE canon AS (
    SELECT row_number() OVER (ORDER BY borrower_id) AS rn,
           encode(sha256(convert_to(
               borrower_id::text || chr(31) || legal_name || chr(31) || tax_id || chr(31) ||
               credit_score::text || chr(31) || deposit_balance::text || chr(31) ||
               years_in_business::text || chr(31) ||
               to_char(created_at, 'YYYY-MM-DD HH24:MI:SS'), 'UTF8')), 'hex') AS row_hash
      FROM borrower
), fold AS (
    SELECT 0 AS rn, repeat('0', 64) AS h
    UNION ALL
    SELECT c.rn, encode(sha256(convert_to(f.h || c.row_hash, 'UTF8')), 'hex')
      FROM fold f JOIN canon c ON c.rn = f.rn + 1
)
SELECT h AS table_hash FROM fold ORDER BY rn DESC LIMIT 1;
```

and for the order-independent cross-check:

```sql
SELECT sum(('x' || substr(row_hash, 1, 15))::bit(60)::bigint::numeric) AS row_hash_sum FROM canon;
```

The specification was validated by re-implementing it in Python from this
document alone and reproducing Oracle's `BORROWER` `table_hash`
(`f3d7e0ef…33b180b4`) exactly.

## Determinism guarantees

`baseline.json` contains no timestamps, host names, durations or run counters,
and `to-json.py` writes keys in a fixed order with a two-space indent and a
trailing newline, so repeated runs against identical data are byte-identical
(verified across repeated runs and a full `docker compose down -v` +
`setup-db.sh` re-initialisation).

Two things are deliberately **excluded** from the baseline because they are not
stable across a re-initialisation and are not data:

* system-generated constraint and index names (`SYS_Cnnnnnnn`) — they come from
  an instance-wide counter and are not guaranteed to repeat;
* physical statistics (blocks, extents, `NUM_ROWS` from the optimizer).

Everything in `baseline.json` is derived from committed seed data with literal
dates, so nothing depends on the wall clock. The `CREATED_AT` columns default
to `SYSDATE`, but no seeded row uses that default — a future seed row that did
would make the baseline non-reproducible.
