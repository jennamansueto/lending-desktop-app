-- ============================================================================
-- Postgres counterpart of checks-oracle.sql (Phase 1C deliverable).
--
-- Emits the SAME line format and the SAME labels as the Oracle baseline, so the
-- migrated Postgres database can be verified with a plain `diff` against
-- baseline-oracle.txt:
--
--   psql -qAt -f database/checks/checks-postgres.sql lending > baseline-postgres.txt
--   diff database/checks/baseline-oracle.txt baseline-postgres.txt
--
-- `-q` matters: without it psql echoes command tags ("SET") into the report.
-- Every ORDER BY uses `COLLATE "C"` so the report is sorted byte-wise, matching
-- Oracle's NLS_SORT=BINARY (the default en_US.UTF-8 collation ignores '_' vs
-- '|' ordering and would reorder the SUM / SUM_ROUND2 and PAYMENT /
-- PAYMENT_SCHEDULE lines).
--
-- Primitive mapping (verified empirically against Oracle 23 Free and Postgres 16
-- for the value shapes present in the seed data — see docs/data-profile.md):
--   STANDARD_HASH(s,'MD5')                        -> md5(s)                (hex digest)
--   TO_NUMBER(SUBSTR(h,1,8),'XXXXXXXX')           -> ('x'||lpad(substr(h,1,8),16,'0'))::bit(64)::bigint
--   TO_CHAR(n,'FM99999999999999999990.000000')    -> to_char(n,'FM99999999999999999990.000000')
--   TO_CHAR(d,'YYYY-MM-DD HH24:MI:SS')            -> to_char(d,'YYYY-MM-DD HH24:MI:SS')
--   NVL(x, '\N')                                  -> coalesce(x, '\N')
--
-- This file assumes the migrated schema keeps the same table/column names
-- (folded to lower case by Postgres) and that Oracle DATE columns land in
-- Postgres as `timestamp(0)` (or `date`, which renders identically through the
-- DATEFMT above).
-- ============================================================================

\pset tuples_only on
\pset format unaligned
\pset footer off
SET client_min_messages = warning;
SET lc_numeric = 'C';
SET intervalstyle = 'iso_8601';

\echo # LENDING DATA CHECKSUM BASELINE (schema-version: schema.sql @ Phase 1C)
\echo # format: CHECK|TABLE|KIND|COLUMN|VALUE
-- Emitted through SELECT, not \echo: psql parses the '\N' token in this line as
-- a meta-command.
SELECT '# NUMFMT=FM99999999999999999990.000000 DATEFMT=YYYY-MM-DD HH24:MI:SS NULLTOK=\N SEP=|';

\echo ## SECTION ROW_COUNTS

SELECT line FROM (
  SELECT 'CHECK|BORROWER|ROW_COUNT|-|'         || count(*)::text AS line FROM borrower
  UNION ALL SELECT 'CHECK|LOAN|ROW_COUNT|-|'             || count(*)::text FROM loan
  UNION ALL SELECT 'CHECK|LOAN_APPLICATION|ROW_COUNT|-|' || count(*)::text FROM loan_application
  UNION ALL SELECT 'CHECK|PAYMENT|ROW_COUNT|-|'          || count(*)::text FROM payment
  UNION ALL SELECT 'CHECK|PAYMENT_SCHEDULE|ROW_COUNT|-|' || count(*)::text FROM payment_schedule
) s ORDER BY line COLLATE "C";

\echo ## SECTION NUMERIC_AGGREGATES

-- BORROWER
SELECT line FROM (
  SELECT 'CHECK|BORROWER|SUM|BORROWER_ID|'              || coalesce(to_char(sum(borrower_id), 'FM99999999999999999990.000000'), '\N') AS line FROM borrower
  UNION ALL SELECT 'CHECK|BORROWER|SUM_ROUND2|BORROWER_ID|'   || coalesce(to_char(sum(round(borrower_id, 2)), 'FM99999999999999999990.000000'), '\N') FROM borrower
  UNION ALL SELECT 'CHECK|BORROWER|NULL_COUNT|BORROWER_ID|'   || (count(*) - count(borrower_id))::text FROM borrower
  UNION ALL SELECT 'CHECK|BORROWER|SUM|CREDIT_SCORE|'         || coalesce(to_char(sum(credit_score), 'FM99999999999999999990.000000'), '\N') FROM borrower
  UNION ALL SELECT 'CHECK|BORROWER|SUM_ROUND2|CREDIT_SCORE|'  || coalesce(to_char(sum(round(credit_score, 2)), 'FM99999999999999999990.000000'), '\N') FROM borrower
  UNION ALL SELECT 'CHECK|BORROWER|NULL_COUNT|CREDIT_SCORE|'  || (count(*) - count(credit_score))::text FROM borrower
  UNION ALL SELECT 'CHECK|BORROWER|SUM|DEPOSIT_BALANCE|'        || coalesce(to_char(sum(deposit_balance), 'FM99999999999999999990.000000'), '\N') FROM borrower
  UNION ALL SELECT 'CHECK|BORROWER|SUM_ROUND2|DEPOSIT_BALANCE|' || coalesce(to_char(sum(round(deposit_balance, 2)), 'FM99999999999999999990.000000'), '\N') FROM borrower
  UNION ALL SELECT 'CHECK|BORROWER|NULL_COUNT|DEPOSIT_BALANCE|' || (count(*) - count(deposit_balance))::text FROM borrower
  UNION ALL SELECT 'CHECK|BORROWER|SUM|YEARS_IN_BUSINESS|'        || coalesce(to_char(sum(years_in_business), 'FM99999999999999999990.000000'), '\N') FROM borrower
  UNION ALL SELECT 'CHECK|BORROWER|SUM_ROUND2|YEARS_IN_BUSINESS|' || coalesce(to_char(sum(round(years_in_business, 2)), 'FM99999999999999999990.000000'), '\N') FROM borrower
  UNION ALL SELECT 'CHECK|BORROWER|NULL_COUNT|YEARS_IN_BUSINESS|' || (count(*) - count(years_in_business))::text FROM borrower
) s ORDER BY line COLLATE "C";

-- LOAN_APPLICATION
SELECT line FROM (
  SELECT 'CHECK|LOAN_APPLICATION|SUM|APP_ID|'              || coalesce(to_char(sum(app_id), 'FM99999999999999999990.000000'), '\N') AS line FROM loan_application
  UNION ALL SELECT 'CHECK|LOAN_APPLICATION|SUM_ROUND2|APP_ID|'   || coalesce(to_char(sum(round(app_id, 2)), 'FM99999999999999999990.000000'), '\N') FROM loan_application
  UNION ALL SELECT 'CHECK|LOAN_APPLICATION|NULL_COUNT|APP_ID|'   || (count(*) - count(app_id))::text FROM loan_application
  UNION ALL SELECT 'CHECK|LOAN_APPLICATION|SUM|BORROWER_ID|'          || coalesce(to_char(sum(borrower_id), 'FM99999999999999999990.000000'), '\N') FROM loan_application
  UNION ALL SELECT 'CHECK|LOAN_APPLICATION|SUM_ROUND2|BORROWER_ID|'   || coalesce(to_char(sum(round(borrower_id, 2)), 'FM99999999999999999990.000000'), '\N') FROM loan_application
  UNION ALL SELECT 'CHECK|LOAN_APPLICATION|NULL_COUNT|BORROWER_ID|'   || (count(*) - count(borrower_id))::text FROM loan_application
  UNION ALL SELECT 'CHECK|LOAN_APPLICATION|SUM|AMOUNT|'          || coalesce(to_char(sum(amount), 'FM99999999999999999990.000000'), '\N') FROM loan_application
  UNION ALL SELECT 'CHECK|LOAN_APPLICATION|SUM_ROUND2|AMOUNT|'   || coalesce(to_char(sum(round(amount, 2)), 'FM99999999999999999990.000000'), '\N') FROM loan_application
  UNION ALL SELECT 'CHECK|LOAN_APPLICATION|NULL_COUNT|AMOUNT|'   || (count(*) - count(amount))::text FROM loan_application
  UNION ALL SELECT 'CHECK|LOAN_APPLICATION|SUM|TERM_MONTHS|'          || coalesce(to_char(sum(term_months), 'FM99999999999999999990.000000'), '\N') FROM loan_application
  UNION ALL SELECT 'CHECK|LOAN_APPLICATION|SUM_ROUND2|TERM_MONTHS|'   || coalesce(to_char(sum(round(term_months, 2)), 'FM99999999999999999990.000000'), '\N') FROM loan_application
  UNION ALL SELECT 'CHECK|LOAN_APPLICATION|NULL_COUNT|TERM_MONTHS|'   || (count(*) - count(term_months))::text FROM loan_application
  UNION ALL SELECT 'CHECK|LOAN_APPLICATION|SUM|CREDIT_SCORE|'          || coalesce(to_char(sum(credit_score), 'FM99999999999999999990.000000'), '\N') FROM loan_application
  UNION ALL SELECT 'CHECK|LOAN_APPLICATION|SUM_ROUND2|CREDIT_SCORE|'   || coalesce(to_char(sum(round(credit_score, 2)), 'FM99999999999999999990.000000'), '\N') FROM loan_application
  UNION ALL SELECT 'CHECK|LOAN_APPLICATION|NULL_COUNT|CREDIT_SCORE|'   || (count(*) - count(credit_score))::text FROM loan_application
  UNION ALL SELECT 'CHECK|LOAN_APPLICATION|SUM|DTI|'          || coalesce(to_char(sum(dti), 'FM99999999999999999990.000000'), '\N') FROM loan_application
  UNION ALL SELECT 'CHECK|LOAN_APPLICATION|SUM_ROUND2|DTI|'   || coalesce(to_char(sum(round(dti, 2)), 'FM99999999999999999990.000000'), '\N') FROM loan_application
  UNION ALL SELECT 'CHECK|LOAN_APPLICATION|NULL_COUNT|DTI|'   || (count(*) - count(dti))::text FROM loan_application
  UNION ALL SELECT 'CHECK|LOAN_APPLICATION|SUM|LTV|'          || coalesce(to_char(sum(ltv), 'FM99999999999999999990.000000'), '\N') FROM loan_application
  UNION ALL SELECT 'CHECK|LOAN_APPLICATION|SUM_ROUND2|LTV|'   || coalesce(to_char(sum(round(ltv, 2)), 'FM99999999999999999990.000000'), '\N') FROM loan_application
  UNION ALL SELECT 'CHECK|LOAN_APPLICATION|NULL_COUNT|LTV|'   || (count(*) - count(ltv))::text FROM loan_application
) s ORDER BY line COLLATE "C";

-- LOAN
SELECT line FROM (
  SELECT 'CHECK|LOAN|SUM|LOAN_ID|'              || coalesce(to_char(sum(loan_id), 'FM99999999999999999990.000000'), '\N') AS line FROM loan
  UNION ALL SELECT 'CHECK|LOAN|SUM_ROUND2|LOAN_ID|'   || coalesce(to_char(sum(round(loan_id, 2)), 'FM99999999999999999990.000000'), '\N') FROM loan
  UNION ALL SELECT 'CHECK|LOAN|NULL_COUNT|LOAN_ID|'   || (count(*) - count(loan_id))::text FROM loan
  UNION ALL SELECT 'CHECK|LOAN|SUM|APP_ID|'           || coalesce(to_char(sum(app_id), 'FM99999999999999999990.000000'), '\N') FROM loan
  UNION ALL SELECT 'CHECK|LOAN|SUM_ROUND2|APP_ID|'    || coalesce(to_char(sum(round(app_id, 2)), 'FM99999999999999999990.000000'), '\N') FROM loan
  UNION ALL SELECT 'CHECK|LOAN|NULL_COUNT|APP_ID|'    || (count(*) - count(app_id))::text FROM loan
  UNION ALL SELECT 'CHECK|LOAN|SUM|BORROWER_ID|'          || coalesce(to_char(sum(borrower_id), 'FM99999999999999999990.000000'), '\N') FROM loan
  UNION ALL SELECT 'CHECK|LOAN|SUM_ROUND2|BORROWER_ID|'   || coalesce(to_char(sum(round(borrower_id, 2)), 'FM99999999999999999990.000000'), '\N') FROM loan
  UNION ALL SELECT 'CHECK|LOAN|NULL_COUNT|BORROWER_ID|'   || (count(*) - count(borrower_id))::text FROM loan
  UNION ALL SELECT 'CHECK|LOAN|SUM|PRINCIPAL|'          || coalesce(to_char(sum(principal), 'FM99999999999999999990.000000'), '\N') FROM loan
  UNION ALL SELECT 'CHECK|LOAN|SUM_ROUND2|PRINCIPAL|'   || coalesce(to_char(sum(round(principal, 2)), 'FM99999999999999999990.000000'), '\N') FROM loan
  UNION ALL SELECT 'CHECK|LOAN|NULL_COUNT|PRINCIPAL|'   || (count(*) - count(principal))::text FROM loan
  UNION ALL SELECT 'CHECK|LOAN|SUM|ANNUAL_RATE|'          || coalesce(to_char(sum(annual_rate), 'FM99999999999999999990.000000'), '\N') FROM loan
  UNION ALL SELECT 'CHECK|LOAN|SUM_ROUND2|ANNUAL_RATE|'   || coalesce(to_char(sum(round(annual_rate, 2)), 'FM99999999999999999990.000000'), '\N') FROM loan
  UNION ALL SELECT 'CHECK|LOAN|NULL_COUNT|ANNUAL_RATE|'   || (count(*) - count(annual_rate))::text FROM loan
  UNION ALL SELECT 'CHECK|LOAN|SUM|TERM_MONTHS|'          || coalesce(to_char(sum(term_months), 'FM99999999999999999990.000000'), '\N') FROM loan
  UNION ALL SELECT 'CHECK|LOAN|SUM_ROUND2|TERM_MONTHS|'   || coalesce(to_char(sum(round(term_months, 2)), 'FM99999999999999999990.000000'), '\N') FROM loan
  UNION ALL SELECT 'CHECK|LOAN|NULL_COUNT|TERM_MONTHS|'   || (count(*) - count(term_months))::text FROM loan
  UNION ALL SELECT 'CHECK|LOAN|SUM|ORIG_FEE|'          || coalesce(to_char(sum(orig_fee), 'FM99999999999999999990.000000'), '\N') FROM loan
  UNION ALL SELECT 'CHECK|LOAN|SUM_ROUND2|ORIG_FEE|'   || coalesce(to_char(sum(round(orig_fee, 2)), 'FM99999999999999999990.000000'), '\N') FROM loan
  UNION ALL SELECT 'CHECK|LOAN|NULL_COUNT|ORIG_FEE|'   || (count(*) - count(orig_fee))::text FROM loan
) s ORDER BY line COLLATE "C";

-- PAYMENT_SCHEDULE
SELECT line FROM (
  SELECT 'CHECK|PAYMENT_SCHEDULE|SUM|LOAN_ID|'              || coalesce(to_char(sum(loan_id), 'FM99999999999999999990.000000'), '\N') AS line FROM payment_schedule
  UNION ALL SELECT 'CHECK|PAYMENT_SCHEDULE|SUM_ROUND2|LOAN_ID|'   || coalesce(to_char(sum(round(loan_id, 2)), 'FM99999999999999999990.000000'), '\N') FROM payment_schedule
  UNION ALL SELECT 'CHECK|PAYMENT_SCHEDULE|NULL_COUNT|LOAN_ID|'   || (count(*) - count(loan_id))::text FROM payment_schedule
  UNION ALL SELECT 'CHECK|PAYMENT_SCHEDULE|SUM|PERIOD_NO|'          || coalesce(to_char(sum(period_no), 'FM99999999999999999990.000000'), '\N') FROM payment_schedule
  UNION ALL SELECT 'CHECK|PAYMENT_SCHEDULE|SUM_ROUND2|PERIOD_NO|'   || coalesce(to_char(sum(round(period_no, 2)), 'FM99999999999999999990.000000'), '\N') FROM payment_schedule
  UNION ALL SELECT 'CHECK|PAYMENT_SCHEDULE|NULL_COUNT|PERIOD_NO|'   || (count(*) - count(period_no))::text FROM payment_schedule
  UNION ALL SELECT 'CHECK|PAYMENT_SCHEDULE|SUM|PAYMENT_AMT|'          || coalesce(to_char(sum(payment_amt), 'FM99999999999999999990.000000'), '\N') FROM payment_schedule
  UNION ALL SELECT 'CHECK|PAYMENT_SCHEDULE|SUM_ROUND2|PAYMENT_AMT|'   || coalesce(to_char(sum(round(payment_amt, 2)), 'FM99999999999999999990.000000'), '\N') FROM payment_schedule
  UNION ALL SELECT 'CHECK|PAYMENT_SCHEDULE|NULL_COUNT|PAYMENT_AMT|'   || (count(*) - count(payment_amt))::text FROM payment_schedule
  UNION ALL SELECT 'CHECK|PAYMENT_SCHEDULE|SUM|INTEREST_AMT|'          || coalesce(to_char(sum(interest_amt), 'FM99999999999999999990.000000'), '\N') FROM payment_schedule
  UNION ALL SELECT 'CHECK|PAYMENT_SCHEDULE|SUM_ROUND2|INTEREST_AMT|'   || coalesce(to_char(sum(round(interest_amt, 2)), 'FM99999999999999999990.000000'), '\N') FROM payment_schedule
  UNION ALL SELECT 'CHECK|PAYMENT_SCHEDULE|NULL_COUNT|INTEREST_AMT|'   || (count(*) - count(interest_amt))::text FROM payment_schedule
  UNION ALL SELECT 'CHECK|PAYMENT_SCHEDULE|SUM|PRINCIPAL_AMT|'          || coalesce(to_char(sum(principal_amt), 'FM99999999999999999990.000000'), '\N') FROM payment_schedule
  UNION ALL SELECT 'CHECK|PAYMENT_SCHEDULE|SUM_ROUND2|PRINCIPAL_AMT|'   || coalesce(to_char(sum(round(principal_amt, 2)), 'FM99999999999999999990.000000'), '\N') FROM payment_schedule
  UNION ALL SELECT 'CHECK|PAYMENT_SCHEDULE|NULL_COUNT|PRINCIPAL_AMT|'   || (count(*) - count(principal_amt))::text FROM payment_schedule
  UNION ALL SELECT 'CHECK|PAYMENT_SCHEDULE|SUM|BALANCE_AFTER|'          || coalesce(to_char(sum(balance_after), 'FM99999999999999999990.000000'), '\N') FROM payment_schedule
  UNION ALL SELECT 'CHECK|PAYMENT_SCHEDULE|SUM_ROUND2|BALANCE_AFTER|'   || coalesce(to_char(sum(round(balance_after, 2)), 'FM99999999999999999990.000000'), '\N') FROM payment_schedule
  UNION ALL SELECT 'CHECK|PAYMENT_SCHEDULE|NULL_COUNT|BALANCE_AFTER|'   || (count(*) - count(balance_after))::text FROM payment_schedule
) s ORDER BY line COLLATE "C";

-- PAYMENT
SELECT line FROM (
  SELECT 'CHECK|PAYMENT|SUM|PAYMENT_ID|'              || coalesce(to_char(sum(payment_id), 'FM99999999999999999990.000000'), '\N') AS line FROM payment
  UNION ALL SELECT 'CHECK|PAYMENT|SUM_ROUND2|PAYMENT_ID|'   || coalesce(to_char(sum(round(payment_id, 2)), 'FM99999999999999999990.000000'), '\N') FROM payment
  UNION ALL SELECT 'CHECK|PAYMENT|NULL_COUNT|PAYMENT_ID|'   || (count(*) - count(payment_id))::text FROM payment
  UNION ALL SELECT 'CHECK|PAYMENT|SUM|LOAN_ID|'          || coalesce(to_char(sum(loan_id), 'FM99999999999999999990.000000'), '\N') FROM payment
  UNION ALL SELECT 'CHECK|PAYMENT|SUM_ROUND2|LOAN_ID|'   || coalesce(to_char(sum(round(loan_id, 2)), 'FM99999999999999999990.000000'), '\N') FROM payment
  UNION ALL SELECT 'CHECK|PAYMENT|NULL_COUNT|LOAN_ID|'   || (count(*) - count(loan_id))::text FROM payment
  UNION ALL SELECT 'CHECK|PAYMENT|SUM|PERIOD_NO|'          || coalesce(to_char(sum(period_no), 'FM99999999999999999990.000000'), '\N') FROM payment
  UNION ALL SELECT 'CHECK|PAYMENT|SUM_ROUND2|PERIOD_NO|'   || coalesce(to_char(sum(round(period_no, 2)), 'FM99999999999999999990.000000'), '\N') FROM payment
  UNION ALL SELECT 'CHECK|PAYMENT|NULL_COUNT|PERIOD_NO|'   || (count(*) - count(period_no))::text FROM payment
  UNION ALL SELECT 'CHECK|PAYMENT|SUM|AMOUNT|'          || coalesce(to_char(sum(amount), 'FM99999999999999999990.000000'), '\N') FROM payment
  UNION ALL SELECT 'CHECK|PAYMENT|SUM_ROUND2|AMOUNT|'   || coalesce(to_char(sum(round(amount, 2)), 'FM99999999999999999990.000000'), '\N') FROM payment
  UNION ALL SELECT 'CHECK|PAYMENT|NULL_COUNT|AMOUNT|'   || (count(*) - count(amount))::text FROM payment
  UNION ALL SELECT 'CHECK|PAYMENT|SUM|DAYS_LATE|'          || coalesce(to_char(sum(days_late), 'FM99999999999999999990.000000'), '\N') FROM payment
  UNION ALL SELECT 'CHECK|PAYMENT|SUM_ROUND2|DAYS_LATE|'   || coalesce(to_char(sum(round(days_late, 2)), 'FM99999999999999999990.000000'), '\N') FROM payment
  UNION ALL SELECT 'CHECK|PAYMENT|NULL_COUNT|DAYS_LATE|'   || (count(*) - count(days_late))::text FROM payment
  UNION ALL SELECT 'CHECK|PAYMENT|SUM|LATE_FEE|'          || coalesce(to_char(sum(late_fee), 'FM99999999999999999990.000000'), '\N') FROM payment
  UNION ALL SELECT 'CHECK|PAYMENT|SUM_ROUND2|LATE_FEE|'   || coalesce(to_char(sum(round(late_fee, 2)), 'FM99999999999999999990.000000'), '\N') FROM payment
  UNION ALL SELECT 'CHECK|PAYMENT|NULL_COUNT|LATE_FEE|'   || (count(*) - count(late_fee))::text FROM payment
) s ORDER BY line COLLATE "C";

\echo ## SECTION TEXT_COLUMN_HASHES
SELECT line FROM (
  SELECT 'CHECK|BORROWER|TEXT_HASH|LEGAL_NAME|' ||
         coalesce(sum(('x' || lpad(substr(md5(coalesce(legal_name, '\N')), 1, 8), 16, '0'))::bit(64)::bigint)::text, '\N') AS line
    FROM borrower
  UNION ALL
  SELECT 'CHECK|BORROWER|TEXT_HASH|TAX_ID|' ||
         coalesce(sum(('x' || lpad(substr(md5(coalesce(tax_id, '\N')), 1, 8), 16, '0'))::bit(64)::bigint)::text, '\N')
    FROM borrower
  UNION ALL
  SELECT 'CHECK|LOAN_APPLICATION|TEXT_HASH|PRODUCT_TYPE|' ||
         coalesce(sum(('x' || lpad(substr(md5(coalesce(product_type, '\N')), 1, 8), 16, '0'))::bit(64)::bigint)::text, '\N')
    FROM loan_application
  UNION ALL
  SELECT 'CHECK|LOAN_APPLICATION|TEXT_HASH|STATUS|' ||
         coalesce(sum(('x' || lpad(substr(md5(coalesce(status, '\N')), 1, 8), 16, '0'))::bit(64)::bigint)::text, '\N')
    FROM loan_application
  UNION ALL
  SELECT 'CHECK|LOAN|TEXT_HASH|PRODUCT_TYPE|' ||
         coalesce(sum(('x' || lpad(substr(md5(coalesce(product_type, '\N')), 1, 8), 16, '0'))::bit(64)::bigint)::text, '\N')
    FROM loan
  UNION ALL
  SELECT 'CHECK|LOAN|TEXT_HASH|STATUS|' ||
         coalesce(sum(('x' || lpad(substr(md5(coalesce(status, '\N')), 1, 8), 16, '0'))::bit(64)::bigint)::text, '\N')
    FROM loan
) s ORDER BY line COLLATE "C";

\echo ## SECTION DATE_COLUMN_HASHES
SELECT line FROM (
  SELECT 'CHECK|BORROWER|DATE_HASH|CREATED_AT|' ||
         coalesce(sum(('x' || lpad(substr(md5(coalesce(to_char(created_at, 'YYYY-MM-DD HH24:MI:SS'), '\N')), 1, 8), 16, '0'))::bit(64)::bigint)::text, '\N') AS line
    FROM borrower
  UNION ALL
  SELECT 'CHECK|LOAN_APPLICATION|DATE_HASH|CREATED_AT|' ||
         coalesce(sum(('x' || lpad(substr(md5(coalesce(to_char(created_at, 'YYYY-MM-DD HH24:MI:SS'), '\N')), 1, 8), 16, '0'))::bit(64)::bigint)::text, '\N')
    FROM loan_application
  UNION ALL
  SELECT 'CHECK|LOAN|DATE_HASH|FUNDED_DATE|' ||
         coalesce(sum(('x' || lpad(substr(md5(coalesce(to_char(funded_date, 'YYYY-MM-DD HH24:MI:SS'), '\N')), 1, 8), 16, '0'))::bit(64)::bigint)::text, '\N')
    FROM loan
  UNION ALL
  SELECT 'CHECK|PAYMENT_SCHEDULE|DATE_HASH|DUE_DATE|' ||
         coalesce(sum(('x' || lpad(substr(md5(coalesce(to_char(due_date, 'YYYY-MM-DD HH24:MI:SS'), '\N')), 1, 8), 16, '0'))::bit(64)::bigint)::text, '\N')
    FROM payment_schedule
  UNION ALL
  SELECT 'CHECK|PAYMENT|DATE_HASH|PAID_DATE|' ||
         coalesce(sum(('x' || lpad(substr(md5(coalesce(to_char(paid_date, 'YYYY-MM-DD HH24:MI:SS'), '\N')), 1, 8), 16, '0'))::bit(64)::bigint)::text, '\N')
    FROM payment
  UNION ALL
  SELECT 'CHECK|PAYMENT_SCHEDULE|DATE_MIN|DUE_DATE|' ||
         coalesce(to_char(min(due_date), 'YYYY-MM-DD HH24:MI:SS'), '\N')
    FROM payment_schedule
  UNION ALL
  SELECT 'CHECK|PAYMENT_SCHEDULE|DATE_MAX|DUE_DATE|' ||
         coalesce(to_char(max(due_date), 'YYYY-MM-DD HH24:MI:SS'), '\N')
    FROM payment_schedule
) s ORDER BY line COLLATE "C";

\echo ## SECTION ROW_HASHES
SELECT line FROM (
  SELECT 'CHECK|BORROWER|ROW_HASH|-|' || coalesce(sum(('x' || lpad(substr(md5(
             to_char(borrower_id, 'FM99999999999999999990.000000') || '|' ||
             coalesce(legal_name, '\N') || '|' ||
             coalesce(tax_id, '\N') || '|' ||
             to_char(credit_score, 'FM99999999999999999990.000000') || '|' ||
             to_char(deposit_balance, 'FM99999999999999999990.000000') || '|' ||
             to_char(years_in_business, 'FM99999999999999999990.000000') || '|' ||
             coalesce(to_char(created_at, 'YYYY-MM-DD HH24:MI:SS'), '\N')
         ), 1, 8), 16, '0'))::bit(64)::bigint)::text, '\N') AS line
    FROM borrower
  UNION ALL
  SELECT 'CHECK|LOAN_APPLICATION|ROW_HASH|-|' || coalesce(sum(('x' || lpad(substr(md5(
             to_char(app_id, 'FM99999999999999999990.000000') || '|' ||
             to_char(borrower_id, 'FM99999999999999999990.000000') || '|' ||
             coalesce(product_type, '\N') || '|' ||
             to_char(amount, 'FM99999999999999999990.000000') || '|' ||
             to_char(term_months, 'FM99999999999999999990.000000') || '|' ||
             to_char(credit_score, 'FM99999999999999999990.000000') || '|' ||
             coalesce(to_char(dti, 'FM99999999999999999990.000000'), '\N') || '|' ||
             coalesce(to_char(ltv, 'FM99999999999999999990.000000'), '\N') || '|' ||
             coalesce(status, '\N') || '|' ||
             coalesce(to_char(created_at, 'YYYY-MM-DD HH24:MI:SS'), '\N')
         ), 1, 8), 16, '0'))::bit(64)::bigint)::text, '\N')
    FROM loan_application
  UNION ALL
  SELECT 'CHECK|LOAN|ROW_HASH|-|' || coalesce(sum(('x' || lpad(substr(md5(
             to_char(loan_id, 'FM99999999999999999990.000000') || '|' ||
             coalesce(to_char(app_id, 'FM99999999999999999990.000000'), '\N') || '|' ||
             to_char(borrower_id, 'FM99999999999999999990.000000') || '|' ||
             coalesce(product_type, '\N') || '|' ||
             to_char(principal, 'FM99999999999999999990.000000') || '|' ||
             to_char(annual_rate, 'FM99999999999999999990.000000') || '|' ||
             to_char(term_months, 'FM99999999999999999990.000000') || '|' ||
             to_char(orig_fee, 'FM99999999999999999990.000000') || '|' ||
             coalesce(to_char(funded_date, 'YYYY-MM-DD HH24:MI:SS'), '\N') || '|' ||
             coalesce(status, '\N')
         ), 1, 8), 16, '0'))::bit(64)::bigint)::text, '\N')
    FROM loan
  UNION ALL
  SELECT 'CHECK|PAYMENT_SCHEDULE|ROW_HASH|-|' || coalesce(sum(('x' || lpad(substr(md5(
             to_char(loan_id, 'FM99999999999999999990.000000') || '|' ||
             to_char(period_no, 'FM99999999999999999990.000000') || '|' ||
             coalesce(to_char(due_date, 'YYYY-MM-DD HH24:MI:SS'), '\N') || '|' ||
             to_char(payment_amt, 'FM99999999999999999990.000000') || '|' ||
             to_char(interest_amt, 'FM99999999999999999990.000000') || '|' ||
             to_char(principal_amt, 'FM99999999999999999990.000000') || '|' ||
             to_char(balance_after, 'FM99999999999999999990.000000')
         ), 1, 8), 16, '0'))::bit(64)::bigint)::text, '\N')
    FROM payment_schedule
  UNION ALL
  SELECT 'CHECK|PAYMENT|ROW_HASH|-|' || coalesce(sum(('x' || lpad(substr(md5(
             to_char(payment_id, 'FM99999999999999999990.000000') || '|' ||
             to_char(loan_id, 'FM99999999999999999990.000000') || '|' ||
             to_char(period_no, 'FM99999999999999999990.000000') || '|' ||
             coalesce(to_char(paid_date, 'YYYY-MM-DD HH24:MI:SS'), '\N') || '|' ||
             to_char(amount, 'FM99999999999999999990.000000') || '|' ||
             to_char(days_late, 'FM99999999999999999990.000000') || '|' ||
             to_char(late_fee, 'FM99999999999999999990.000000')
         ), 1, 8), 16, '0'))::bit(64)::bigint)::text, '\N')
    FROM payment
) s ORDER BY line COLLATE "C";

\echo ## SECTION SEQUENCES
-- Oracle USER_SEQUENCES.LAST_NUMBER maps to the Postgres sequence's last_value
-- (or start_value when the sequence has never been called).
SELECT line FROM (
  SELECT 'CHECK|SEQ_LOAN_APPLICATION|SEQ_LAST_NUMBER|-|' ||
         coalesce((SELECT last_value FROM pg_sequences WHERE sequencename = 'seq_loan_application'),
                  (SELECT start_value FROM pg_sequences WHERE sequencename = 'seq_loan_application'))::text AS line
  UNION ALL
  SELECT 'CHECK|SEQ_LOAN|SEQ_LAST_NUMBER|-|' ||
         coalesce((SELECT last_value FROM pg_sequences WHERE sequencename = 'seq_loan'),
                  (SELECT start_value FROM pg_sequences WHERE sequencename = 'seq_loan'))::text
  UNION ALL
  SELECT 'CHECK|SEQ_PAYMENT|SEQ_LAST_NUMBER|-|' ||
         coalesce((SELECT last_value FROM pg_sequences WHERE sequencename = 'seq_payment'),
                  (SELECT start_value FROM pg_sequences WHERE sequencename = 'seq_payment'))::text
) s ORDER BY line COLLATE "C";

\echo # END OF BASELINE
