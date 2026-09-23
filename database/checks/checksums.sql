-- ============================================================================
-- Contoso Commercial Lending — Oracle checksum baseline (read-only)
--
-- Emits a stable, machine-readable result set on stdout, one record per line:
--
--   CHK|<TABLE>|ROW_COUNT|<integer>
--   CHK|<TABLE>|SUM|<COLUMN>|<fixed-scale decimal>
--   CHK|<TABLE>|ROW_HASH_SUM|<integer>
--   CHK|<TABLE>|TABLE_HASH|<64 hex chars>
--   SEQ|<SEQUENCE>|<last_number>|<increment_by>|<min_value>|<max_value>|<cycle_flag>|<cache_size>
--
-- The algorithm (canonical row encoding, NULL sentinel, numeric formatting,
-- ordering, folding) is specified in database/checks/README.md. Any Postgres
-- re-implementation must follow that document to reproduce these values
-- bit-for-bit. This script only reads; it never writes to the schema.
--
-- ALGORITHM_VERSION = 1
-- ============================================================================

SET SERVEROUTPUT ON SIZE UNLIMITED FORMAT WRAPPED
SET FEEDBACK OFF
SET HEADING OFF
SET PAGESIZE 0
SET LINESIZE 32767
SET LONG 32767
SET TRIMSPOOL ON
SET TRIMOUT ON
SET VERIFY OFF
SET DEFINE OFF
SET ECHO OFF
SET SQLBLANKLINES ON
WHENEVER SQLERROR EXIT SQL.SQLCODE

-- Pin every session setting the encoding could depend on.
ALTER SESSION SET NLS_NUMERIC_CHARACTERS = '.,';
ALTER SESSION SET NLS_DATE_FORMAT = 'YYYY-MM-DD HH24:MI:SS';
ALTER SESSION SET NLS_SORT = 'BINARY';
ALTER SESSION SET NLS_COMP = 'BINARY';

DECLARE
    -- Canonical rows join fields with CHR(31) (UNIT SEPARATOR); see each query.
    -- Seed of the ordered hash fold: 64 ASCII '0' characters.
    C_SEED CONSTANT VARCHAR2(64) := RPAD('0', 64, '0');

    -- STANDARD_HASH is a SQL-only built-in, hence the SELECT ... FROM DUAL.
    FUNCTION sha256_hex(p_text IN VARCHAR2) RETURN VARCHAR2 IS
        v_hash VARCHAR2(64);
    BEGIN
        SELECT LOWER(STANDARD_HASH(p_text, 'SHA256')) INTO v_hash FROM DUAL;
        RETURN v_hash;
    END;

    PROCEDURE emit_table(p_table IN VARCHAR2, p_row_sql IN VARCHAR2) IS
        v_cur      SYS_REFCURSOR;
        v_row      VARCHAR2(32767);
        v_row_hash VARCHAR2(64);
        v_fold     VARCHAR2(64) := C_SEED;
        v_count    NUMBER := 0;
        v_hash_sum NUMBER := 0;
    BEGIN
        OPEN v_cur FOR p_row_sql;
        LOOP
            FETCH v_cur INTO v_row;
            EXIT WHEN v_cur%NOTFOUND;
            v_row_hash := sha256_hex(v_row);
            v_count    := v_count + 1;
            -- Order-independent cross-check: sum of the first 60 bits of each row hash.
            v_hash_sum := v_hash_sum + TO_NUMBER(SUBSTR(v_row_hash, 1, 15), 'XXXXXXXXXXXXXXX');
            -- Order-dependent fold over rows in primary-key order.
            v_fold     := sha256_hex(v_fold || v_row_hash);
        END LOOP;
        CLOSE v_cur;
        DBMS_OUTPUT.PUT_LINE('CHK|' || p_table || '|ROW_COUNT|'    || TO_CHAR(v_count, 'FM9999999999990'));
        DBMS_OUTPUT.PUT_LINE('CHK|' || p_table || '|ROW_HASH_SUM|' || TO_CHAR(v_hash_sum, 'FM99999999999999999999999999990'));
        DBMS_OUTPUT.PUT_LINE('CHK|' || p_table || '|TABLE_HASH|'   || v_fold);
    END;
BEGIN
    -- ---------------------------------------------------------------- BORROWER
    emit_table('BORROWER', q'[
        SELECT TO_CHAR(BORROWER_ID, 'FM9999999990')
            || CHR(31) || NVL(LEGAL_NAME, '\N')
            || CHR(31) || NVL(TAX_ID, '\N')
            || CHR(31) || TO_CHAR(CREDIT_SCORE, 'FM9990')
            || CHR(31) || TO_CHAR(DEPOSIT_BALANCE, 'FM999999999990.00')
            || CHR(31) || TO_CHAR(YEARS_IN_BUSINESS, 'FM990')
            || CHR(31) || TO_CHAR(CREATED_AT, 'YYYY-MM-DD HH24:MI:SS')
          FROM BORROWER
         ORDER BY BORROWER_ID]');

    -- -------------------------------------------------------- LOAN_APPLICATION
    emit_table('LOAN_APPLICATION', q'[
        SELECT TO_CHAR(APP_ID, 'FM9999999990')
            || CHR(31) || TO_CHAR(BORROWER_ID, 'FM9999999990')
            || CHR(31) || NVL(PRODUCT_TYPE, '\N')
            || CHR(31) || TO_CHAR(AMOUNT, 'FM999999999990.00')
            || CHR(31) || TO_CHAR(TERM_MONTHS, 'FM9990')
            || CHR(31) || TO_CHAR(CREDIT_SCORE, 'FM9990')
            || CHR(31) || NVL(TO_CHAR(DTI, 'FM990.0000'), '\N')
            || CHR(31) || NVL(TO_CHAR(LTV, 'FM990.0000'), '\N')
            || CHR(31) || NVL(STATUS, '\N')
            || CHR(31) || TO_CHAR(CREATED_AT, 'YYYY-MM-DD HH24:MI:SS')
          FROM LOAN_APPLICATION
         ORDER BY APP_ID]');

    -- -------------------------------------------------------------------- LOAN
    emit_table('LOAN', q'[
        SELECT TO_CHAR(LOAN_ID, 'FM9999999990')
            || CHR(31) || NVL(TO_CHAR(APP_ID, 'FM9999999990'), '\N')
            || CHR(31) || TO_CHAR(BORROWER_ID, 'FM9999999990')
            || CHR(31) || NVL(PRODUCT_TYPE, '\N')
            || CHR(31) || TO_CHAR(PRINCIPAL, 'FM999999999990.00')
            || CHR(31) || TO_CHAR(ANNUAL_RATE, 'FM990.000')
            || CHR(31) || TO_CHAR(TERM_MONTHS, 'FM9990')
            || CHR(31) || TO_CHAR(ORIG_FEE, 'FM9999999990.00')
            || CHR(31) || TO_CHAR(FUNDED_DATE, 'YYYY-MM-DD HH24:MI:SS')
            || CHR(31) || NVL(STATUS, '\N')
          FROM LOAN
         ORDER BY LOAN_ID]');

    -- -------------------------------------------------------- PAYMENT_SCHEDULE
    emit_table('PAYMENT_SCHEDULE', q'[
        SELECT TO_CHAR(LOAN_ID, 'FM9999999990')
            || CHR(31) || TO_CHAR(PERIOD_NO, 'FM9990')
            || CHR(31) || TO_CHAR(DUE_DATE, 'YYYY-MM-DD HH24:MI:SS')
            || CHR(31) || TO_CHAR(PAYMENT_AMT, 'FM9999999990.00')
            || CHR(31) || TO_CHAR(INTEREST_AMT, 'FM9999999990.00')
            || CHR(31) || TO_CHAR(PRINCIPAL_AMT, 'FM9999999990.00')
            || CHR(31) || TO_CHAR(BALANCE_AFTER, 'FM999999999990.00')
          FROM PAYMENT_SCHEDULE
         ORDER BY LOAN_ID, PERIOD_NO]');

    -- ----------------------------------------------------------------- PAYMENT
    emit_table('PAYMENT', q'[
        SELECT TO_CHAR(PAYMENT_ID, 'FM9999999990')
            || CHR(31) || TO_CHAR(LOAN_ID, 'FM9999999990')
            || CHR(31) || TO_CHAR(PERIOD_NO, 'FM9990')
            || CHR(31) || TO_CHAR(PAID_DATE, 'YYYY-MM-DD HH24:MI:SS')
            || CHR(31) || TO_CHAR(AMOUNT, 'FM9999999990.00')
            || CHR(31) || TO_CHAR(DAYS_LATE, 'FM9990')
            || CHR(31) || TO_CHAR(LATE_FEE, 'FM99999990.00')
          FROM PAYMENT
         ORDER BY PAYMENT_ID]');
END;
/

-- Per-numeric-column SUMs, emitted in table then column-id order.
-- Scale of the output format always matches the column's declared scale.
SELECT 'CHK|' || tab || '|SUM|' || col || '|' || val AS line FROM (
    SELECT 1 t, 1 c, 'BORROWER' tab, 'BORROWER_ID' col,
           TO_CHAR(SUM(BORROWER_ID), 'FM99999999999999990') val FROM BORROWER
    UNION ALL SELECT 1, 2, 'BORROWER', 'CREDIT_SCORE',
           TO_CHAR(SUM(CREDIT_SCORE), 'FM99999999999999990') FROM BORROWER
    UNION ALL SELECT 1, 3, 'BORROWER', 'DEPOSIT_BALANCE',
           TO_CHAR(SUM(DEPOSIT_BALANCE), 'FM99999999999999999990.00') FROM BORROWER
    UNION ALL SELECT 1, 4, 'BORROWER', 'YEARS_IN_BUSINESS',
           TO_CHAR(SUM(YEARS_IN_BUSINESS), 'FM99999999999999990') FROM BORROWER

    UNION ALL SELECT 2, 1, 'LOAN_APPLICATION', 'APP_ID',
           TO_CHAR(SUM(APP_ID), 'FM99999999999999990') FROM LOAN_APPLICATION
    UNION ALL SELECT 2, 2, 'LOAN_APPLICATION', 'BORROWER_ID',
           TO_CHAR(SUM(BORROWER_ID), 'FM99999999999999990') FROM LOAN_APPLICATION
    UNION ALL SELECT 2, 3, 'LOAN_APPLICATION', 'AMOUNT',
           TO_CHAR(SUM(AMOUNT), 'FM99999999999999999990.00') FROM LOAN_APPLICATION
    UNION ALL SELECT 2, 4, 'LOAN_APPLICATION', 'TERM_MONTHS',
           TO_CHAR(SUM(TERM_MONTHS), 'FM99999999999999990') FROM LOAN_APPLICATION
    UNION ALL SELECT 2, 5, 'LOAN_APPLICATION', 'CREDIT_SCORE',
           TO_CHAR(SUM(CREDIT_SCORE), 'FM99999999999999990') FROM LOAN_APPLICATION
    UNION ALL SELECT 2, 6, 'LOAN_APPLICATION', 'DTI',
           NVL(TO_CHAR(SUM(DTI), 'FM99999999999990.0000'), '\N') FROM LOAN_APPLICATION
    UNION ALL SELECT 2, 7, 'LOAN_APPLICATION', 'LTV',
           NVL(TO_CHAR(SUM(LTV), 'FM99999999999990.0000'), '\N') FROM LOAN_APPLICATION

    UNION ALL SELECT 3, 1, 'LOAN', 'LOAN_ID',
           TO_CHAR(SUM(LOAN_ID), 'FM99999999999999990') FROM LOAN
    UNION ALL SELECT 3, 2, 'LOAN', 'APP_ID',
           NVL(TO_CHAR(SUM(APP_ID), 'FM99999999999999990'), '\N') FROM LOAN
    UNION ALL SELECT 3, 3, 'LOAN', 'BORROWER_ID',
           TO_CHAR(SUM(BORROWER_ID), 'FM99999999999999990') FROM LOAN
    UNION ALL SELECT 3, 4, 'LOAN', 'PRINCIPAL',
           TO_CHAR(SUM(PRINCIPAL), 'FM99999999999999999990.00') FROM LOAN
    UNION ALL SELECT 3, 5, 'LOAN', 'ANNUAL_RATE',
           TO_CHAR(SUM(ANNUAL_RATE), 'FM99999999999990.000') FROM LOAN
    UNION ALL SELECT 3, 6, 'LOAN', 'TERM_MONTHS',
           TO_CHAR(SUM(TERM_MONTHS), 'FM99999999999999990') FROM LOAN
    UNION ALL SELECT 3, 7, 'LOAN', 'ORIG_FEE',
           TO_CHAR(SUM(ORIG_FEE), 'FM999999999999999990.00') FROM LOAN

    UNION ALL SELECT 4, 1, 'PAYMENT_SCHEDULE', 'LOAN_ID',
           TO_CHAR(SUM(LOAN_ID), 'FM99999999999999990') FROM PAYMENT_SCHEDULE
    UNION ALL SELECT 4, 2, 'PAYMENT_SCHEDULE', 'PERIOD_NO',
           TO_CHAR(SUM(PERIOD_NO), 'FM99999999999999990') FROM PAYMENT_SCHEDULE
    UNION ALL SELECT 4, 3, 'PAYMENT_SCHEDULE', 'PAYMENT_AMT',
           TO_CHAR(SUM(PAYMENT_AMT), 'FM999999999999999990.00') FROM PAYMENT_SCHEDULE
    UNION ALL SELECT 4, 4, 'PAYMENT_SCHEDULE', 'INTEREST_AMT',
           TO_CHAR(SUM(INTEREST_AMT), 'FM999999999999999990.00') FROM PAYMENT_SCHEDULE
    UNION ALL SELECT 4, 5, 'PAYMENT_SCHEDULE', 'PRINCIPAL_AMT',
           TO_CHAR(SUM(PRINCIPAL_AMT), 'FM999999999999999990.00') FROM PAYMENT_SCHEDULE
    UNION ALL SELECT 4, 6, 'PAYMENT_SCHEDULE', 'BALANCE_AFTER',
           TO_CHAR(SUM(BALANCE_AFTER), 'FM99999999999999999990.00') FROM PAYMENT_SCHEDULE

    UNION ALL SELECT 5, 1, 'PAYMENT', 'PAYMENT_ID',
           TO_CHAR(SUM(PAYMENT_ID), 'FM99999999999999990') FROM PAYMENT
    UNION ALL SELECT 5, 2, 'PAYMENT', 'LOAN_ID',
           TO_CHAR(SUM(LOAN_ID), 'FM99999999999999990') FROM PAYMENT
    UNION ALL SELECT 5, 3, 'PAYMENT', 'PERIOD_NO',
           TO_CHAR(SUM(PERIOD_NO), 'FM99999999999999990') FROM PAYMENT
    UNION ALL SELECT 5, 4, 'PAYMENT', 'AMOUNT',
           TO_CHAR(SUM(AMOUNT), 'FM999999999999999990.00') FROM PAYMENT
    UNION ALL SELECT 5, 5, 'PAYMENT', 'DAYS_LATE',
           TO_CHAR(SUM(DAYS_LATE), 'FM99999999999999990') FROM PAYMENT
    UNION ALL SELECT 5, 6, 'PAYMENT', 'LATE_FEE',
           TO_CHAR(SUM(LATE_FEE), 'FM9999999999999990.00') FROM PAYMENT
) ORDER BY t, c;

-- Sequence state (Oracle LAST_NUMBER is the next value the instance will hand
-- out from cache; it is part of the baseline because a migrated Postgres
-- sequence must resume from an equivalent point).
SELECT 'SEQ|' || sequence_name
    || '|' || TO_CHAR(last_number, 'FM99999999999999999999999999990')
    || '|' || TO_CHAR(increment_by, 'FM99999999999999999999999999990')
    || '|' || TO_CHAR(min_value, 'FM99999999999999999999999999990')
    || '|' || TO_CHAR(max_value, 'FM99999999999999999999999999990')
    || '|' || cycle_flag
    || '|' || TO_CHAR(cache_size, 'FM99999999999999999999999999990') AS line
  FROM user_sequences
 ORDER BY sequence_name;

EXIT
