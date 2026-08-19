-- =============================================================================
-- Oracle checksum harness for the LENDING schema (pre-migration baseline).
--
--   Usage (inside the lending-oracle container):
--     @/database/checks/checksum_oracle.sql json      -> machine-readable report
--     @/database/checks/checksum_oracle.sql rows      -> per-row canonical strings + hashes
--
--   Prefer the wrapper: database/checks/run-checks.sh   (see README.md)
--
-- READ-ONLY: this script only SELECTs. It never modifies schema, data or PL/SQL.
--
-- The canonical row string and the hash chain are defined in
-- database/checks/README.md and are reproducible on Postgres byte-for-byte;
-- database/checks/checksum_postgres.sql is the reference implementation.
-- =============================================================================

SET SERVEROUTPUT ON SIZE UNLIMITED FORMAT WRAPPED
SET FEEDBACK OFF
SET HEADING OFF
SET PAGESIZE 0
SET LINESIZE 32767
SET TRIMSPOOL ON
SET TAB OFF
SET TRIMOUT ON
SET VERIFY OFF
SET ECHO OFF
SET TERMOUT ON
SET NUMWIDTH 40
-- Deterministic session settings (canonical tokens must not depend on NLS).
ALTER SESSION SET NLS_NUMERIC_CHARACTERS = '.,';
ALTER SESSION SET NLS_DATE_FORMAT = 'YYYY-MM-DD HH24:MI:SS';
ALTER SESSION SET NLS_SORT = 'BINARY';
ALTER SESSION SET NLS_COMP = 'BINARY';

DECLARE
    c_mode        CONSTANT VARCHAR2(10) := LOWER('&1');
    c_spec        CONSTANT VARCHAR2(10) := '1.0';
    c_zero64      CONSTANT VARCHAR2(64) := RPAD('0', 64, '0');

    TYPE t_txt IS TABLE OF VARCHAR2(4000) INDEX BY PLS_INTEGER;

    v_tab      t_txt;   -- table name
    v_pk       t_txt;   -- ORDER BY list (primary key, ascending)
    v_row      t_txt;   -- canonical row-string expression
    v_num      t_txt;   -- comma-separated numeric column names
    v_mask     t_txt;   -- comma-separated TO_CHAR masks, positionally paired with v_num
    v_txtcols  t_txt;   -- comma-separated VARCHAR2 column names (delimiter-collision check)

    v_count    NUMBER;
    v_chain    VARCHAR2(64);
    v_sum      VARCHAR2(200);
    v_collide  NUMBER;
    v_sql      VARCHAR2(32767);
    v_name     VARCHAR2(200);
    v_msk      VARCHAR2(200);

    -- Canonical numeric masks (integer part wide enough for any NUMBER(38,s) sum
    -- present in this schema; FM strips padding, the trailing 0 forces the units
    -- digit so values < 1 render as '0.xxxx').
    c_m0 CONSTANT VARCHAR2(40) := 'FM99999999999999999990';
    c_m2 CONSTANT VARCHAR2(40) := 'FM99999999999999999990.00';
    c_m3 CONSTANT VARCHAR2(40) := 'FM99999999999999999990.000';
    c_m4 CONSTANT VARCHAR2(40) := 'FM99999999999999999990.0000';

    PROCEDURE p(s VARCHAR2) IS BEGIN DBMS_OUTPUT.PUT_LINE(s); END;

    FUNCTION jstr(s VARCHAR2) RETURN VARCHAR2 IS
    BEGIN
        RETURN '"' || REPLACE(REPLACE(s, '\', '\\'), '"', '\"') || '"';
    END;

    -- Number of comma-separated items in a list ('' -> 0).
    FUNCTION items(list VARCHAR2) RETURN PLS_INTEGER IS
    BEGIN
        IF list IS NULL THEN RETURN 0; END IF;
        RETURN LENGTH(list) - LENGTH(REPLACE(list, ',', '')) + 1;
    END;

    FUNCTION item(list VARCHAR2, idx PLS_INTEGER) RETURN VARCHAR2 IS
    BEGIN
        RETURN REGEXP_SUBSTR(list, '[^,]+', 1, idx);
    END;
BEGIN
    -- -------------------------------------------------------------------------
    -- Table definitions. Columns appear in declaration (COLUMN_ID) order.
    -- Canonical tokens: NUMBER -> TO_CHAR with the column's scale mask,
    -- DATE -> 'YYYY-MM-DD HH24:MI:SS', VARCHAR2 -> verbatim, NULL -> '\N'.
    -- Tokens are joined with a single '|'.
    -- -------------------------------------------------------------------------
    v_tab(1) := 'BORROWER';
    v_pk(1)  := 'BORROWER_ID';
    v_row(1) := q'[NVL(TO_CHAR(BORROWER_ID,']' || c_m0 || q'['),'\N')||'|'||
                   NVL(LEGAL_NAME,'\N')||'|'||
                   NVL(TAX_ID,'\N')||'|'||
                   NVL(TO_CHAR(CREDIT_SCORE,']' || c_m0 || q'['),'\N')||'|'||
                   NVL(TO_CHAR(DEPOSIT_BALANCE,']' || c_m2 || q'['),'\N')||'|'||
                   NVL(TO_CHAR(YEARS_IN_BUSINESS,']' || c_m0 || q'['),'\N')||'|'||
                   NVL(TO_CHAR(CREATED_AT,'YYYY-MM-DD HH24:MI:SS'),'\N')]';
    v_num(1)  := 'BORROWER_ID,CREDIT_SCORE,DEPOSIT_BALANCE,YEARS_IN_BUSINESS';
    v_mask(1) := c_m0 || ',' || c_m0 || ',' || c_m2 || ',' || c_m0;
    v_txtcols(1) := 'LEGAL_NAME,TAX_ID';

    v_tab(2) := 'LOAN_APPLICATION';
    v_pk(2)  := 'APP_ID';
    v_row(2) := q'[NVL(TO_CHAR(APP_ID,']' || c_m0 || q'['),'\N')||'|'||
                   NVL(TO_CHAR(BORROWER_ID,']' || c_m0 || q'['),'\N')||'|'||
                   NVL(PRODUCT_TYPE,'\N')||'|'||
                   NVL(TO_CHAR(AMOUNT,']' || c_m2 || q'['),'\N')||'|'||
                   NVL(TO_CHAR(TERM_MONTHS,']' || c_m0 || q'['),'\N')||'|'||
                   NVL(TO_CHAR(CREDIT_SCORE,']' || c_m0 || q'['),'\N')||'|'||
                   NVL(TO_CHAR(DTI,']' || c_m4 || q'['),'\N')||'|'||
                   NVL(TO_CHAR(LTV,']' || c_m4 || q'['),'\N')||'|'||
                   NVL(STATUS,'\N')||'|'||
                   NVL(TO_CHAR(CREATED_AT,'YYYY-MM-DD HH24:MI:SS'),'\N')]';
    v_num(2)  := 'APP_ID,BORROWER_ID,AMOUNT,TERM_MONTHS,CREDIT_SCORE,DTI,LTV';
    v_mask(2) := c_m0 || ',' || c_m0 || ',' || c_m2 || ',' || c_m0 || ',' || c_m0 || ',' || c_m4 || ',' || c_m4;
    v_txtcols(2) := 'PRODUCT_TYPE,STATUS';

    v_tab(3) := 'LOAN';
    v_pk(3)  := 'LOAN_ID';
    v_row(3) := q'[NVL(TO_CHAR(LOAN_ID,']' || c_m0 || q'['),'\N')||'|'||
                   NVL(TO_CHAR(APP_ID,']' || c_m0 || q'['),'\N')||'|'||
                   NVL(TO_CHAR(BORROWER_ID,']' || c_m0 || q'['),'\N')||'|'||
                   NVL(PRODUCT_TYPE,'\N')||'|'||
                   NVL(TO_CHAR(PRINCIPAL,']' || c_m2 || q'['),'\N')||'|'||
                   NVL(TO_CHAR(ANNUAL_RATE,']' || c_m3 || q'['),'\N')||'|'||
                   NVL(TO_CHAR(TERM_MONTHS,']' || c_m0 || q'['),'\N')||'|'||
                   NVL(TO_CHAR(ORIG_FEE,']' || c_m2 || q'['),'\N')||'|'||
                   NVL(TO_CHAR(FUNDED_DATE,'YYYY-MM-DD HH24:MI:SS'),'\N')||'|'||
                   NVL(STATUS,'\N')]';
    v_num(3)  := 'LOAN_ID,APP_ID,BORROWER_ID,PRINCIPAL,ANNUAL_RATE,TERM_MONTHS,ORIG_FEE';
    v_mask(3) := c_m0 || ',' || c_m0 || ',' || c_m0 || ',' || c_m2 || ',' || c_m3 || ',' || c_m0 || ',' || c_m2;
    v_txtcols(3) := 'PRODUCT_TYPE,STATUS';

    v_tab(4) := 'PAYMENT_SCHEDULE';
    v_pk(4)  := 'LOAN_ID, PERIOD_NO';
    v_row(4) := q'[NVL(TO_CHAR(LOAN_ID,']' || c_m0 || q'['),'\N')||'|'||
                   NVL(TO_CHAR(PERIOD_NO,']' || c_m0 || q'['),'\N')||'|'||
                   NVL(TO_CHAR(DUE_DATE,'YYYY-MM-DD HH24:MI:SS'),'\N')||'|'||
                   NVL(TO_CHAR(PAYMENT_AMT,']' || c_m2 || q'['),'\N')||'|'||
                   NVL(TO_CHAR(INTEREST_AMT,']' || c_m2 || q'['),'\N')||'|'||
                   NVL(TO_CHAR(PRINCIPAL_AMT,']' || c_m2 || q'['),'\N')||'|'||
                   NVL(TO_CHAR(BALANCE_AFTER,']' || c_m2 || q'['),'\N')]';
    v_num(4)  := 'LOAN_ID,PERIOD_NO,PAYMENT_AMT,INTEREST_AMT,PRINCIPAL_AMT,BALANCE_AFTER';
    v_mask(4) := c_m0 || ',' || c_m0 || ',' || c_m2 || ',' || c_m2 || ',' || c_m2 || ',' || c_m2;
    v_txtcols(4) := NULL;

    v_tab(5) := 'PAYMENT';
    v_pk(5)  := 'PAYMENT_ID';
    v_row(5) := q'[NVL(TO_CHAR(PAYMENT_ID,']' || c_m0 || q'['),'\N')||'|'||
                   NVL(TO_CHAR(LOAN_ID,']' || c_m0 || q'['),'\N')||'|'||
                   NVL(TO_CHAR(PERIOD_NO,']' || c_m0 || q'['),'\N')||'|'||
                   NVL(TO_CHAR(PAID_DATE,'YYYY-MM-DD HH24:MI:SS'),'\N')||'|'||
                   NVL(TO_CHAR(AMOUNT,']' || c_m2 || q'['),'\N')||'|'||
                   NVL(TO_CHAR(DAYS_LATE,']' || c_m0 || q'['),'\N')||'|'||
                   NVL(TO_CHAR(LATE_FEE,']' || c_m2 || q'['),'\N')]';
    v_num(5)  := 'PAYMENT_ID,LOAN_ID,PERIOD_NO,AMOUNT,DAYS_LATE,LATE_FEE';
    v_mask(5) := c_m0 || ',' || c_m0 || ',' || c_m0 || ',' || c_m2 || ',' || c_m0 || ',' || c_m2;
    v_txtcols(5) := NULL;

    IF c_mode NOT IN ('json', 'rows') THEN
        RAISE_APPLICATION_ERROR(-20001, 'mode must be json or rows');
    END IF;

    IF c_mode = 'json' THEN
        p('{');
        p('  "spec_version": ' || jstr(c_spec) || ',');
        p('  "source_database": "oracle",');
        p('  "schema": "LENDING",');
        p('  "hash_algorithm": "SHA-256",');
        p('  "hash_output": "uppercase hex",');
        p('  "null_token": "\\N",');
        p('  "field_separator": "|",');
        p('  "date_format": "YYYY-MM-DD HH24:MI:SS",');
        p('  "chain_seed": ' || jstr(c_zero64) || ',');
        p('  "tables": [');
    END IF;

    FOR t IN 1 .. v_tab.COUNT LOOP
        EXECUTE IMMEDIATE 'SELECT COUNT(*) FROM ' || v_tab(t) INTO v_count;

        v_sql := 'WITH r AS (SELECT ROW_NUMBER() OVER (ORDER BY ' || v_pk(t) || ') rn, ' ||
                 'RAWTOHEX(STANDARD_HASH(' || v_row(t) || ', ''SHA256'')) rh FROM ' || v_tab(t) || '), ' ||
                 'c(rn, acc) AS (SELECT 0 rn, CAST(''' || c_zero64 || ''' AS VARCHAR2(64)) acc FROM DUAL ' ||
                 'UNION ALL SELECT c.rn + 1, CAST(RAWTOHEX(STANDARD_HASH(c.acc || r.rh, ''SHA256'')) AS VARCHAR2(64)) ' ||
                 'FROM c, r WHERE r.rn = c.rn + 1) ' ||
                 'SELECT acc FROM c WHERE rn = ' || TO_CHAR(v_count, 'FM99999999999999999990');
        EXECUTE IMMEDIATE v_sql INTO v_chain;

        IF c_mode = 'rows' THEN
            v_sql := 'SELECT ''' || v_tab(t) || '''||CHR(9)||TO_CHAR(rn,''FM99999999999999999990'')||CHR(9)||rh||CHR(9)||rs FROM (' ||
                     'SELECT ROW_NUMBER() OVER (ORDER BY ' || v_pk(t) || ') rn, ' ||
                     'RAWTOHEX(STANDARD_HASH(' || v_row(t) || ', ''SHA256'')) rh, ' ||
                     v_row(t) || ' rs FROM ' || v_tab(t) || ') ORDER BY rn';
            DECLARE
                v_cur SYS_REFCURSOR;
                v_line VARCHAR2(32767);
            BEGIN
                OPEN v_cur FOR v_sql;
                LOOP
                    FETCH v_cur INTO v_line;
                    EXIT WHEN v_cur%NOTFOUND;
                    p(v_line);
                END LOOP;
                CLOSE v_cur;
            END;
            p(v_tab(t) || CHR(9) || 'CHAIN' || CHR(9) || v_chain || CHR(9) ||
              'row_count=' || TO_CHAR(v_count, 'FM99999999999999999990'));
        ELSE
            p('    {');
            p('      "table": ' || jstr(v_tab(t)) || ',');
            p('      "order_by": ' || jstr(REPLACE(v_pk(t), ', ', ',')) || ',');
            p('      "row_count": ' || TO_CHAR(v_count, 'FM99999999999999999990') || ',');
            p('      "numeric_sums": {');
            FOR i IN 1 .. items(v_num(t)) LOOP
                v_name := item(v_num(t), i);
                v_msk  := item(v_mask(t), i);
                EXECUTE IMMEDIATE 'SELECT NVL(TO_CHAR(SUM(' || v_name || '), ''' || v_msk || '''), ''\N'') FROM ' || v_tab(t)
                    INTO v_sum;
                p('        ' || jstr(v_name) || ': ' || jstr(v_sum) ||
                  CASE WHEN i < items(v_num(t)) THEN ',' ELSE '' END);
            END LOOP;
            p('      },');
            -- Guard: a '|' or a literal '\N' inside text data would make the
            -- canonical row string ambiguous. Must stay 0.
            v_collide := 0;
            FOR i IN 1 .. items(v_txtcols(t)) LOOP
                v_name := item(v_txtcols(t), i);
                EXECUTE IMMEDIATE 'SELECT COUNT(*) FROM ' || v_tab(t) ||
                    ' WHERE INSTR(' || v_name || ', ''|'') > 0 OR INSTR(' || v_name || ', ''\N'') > 0'
                    INTO v_sum;
                v_collide := v_collide + TO_NUMBER(v_sum);
            END LOOP;
            p('      "delimiter_collisions": ' || TO_CHAR(v_collide, 'FM99999999999999999990') || ',');
            p('      "row_hash_chain": ' || jstr(v_chain));
            p('    }' || CASE WHEN t < v_tab.COUNT THEN ',' ELSE '' END);
        END IF;
    END LOOP;

    IF c_mode = 'json' THEN
        p('  ],');
        p('  "sequences": [');
        DECLARE
            v_cur SYS_REFCURSOR;
            v_sname VARCHAR2(128);
            v_last  NUMBER;
            v_inc   NUMBER;
            v_first BOOLEAN := TRUE;
            v_buf   VARCHAR2(4000);
        BEGIN
            OPEN v_cur FOR 'SELECT SEQUENCE_NAME, LAST_NUMBER, INCREMENT_BY FROM USER_SEQUENCES ORDER BY SEQUENCE_NAME';
            LOOP
                FETCH v_cur INTO v_sname, v_last, v_inc;
                EXIT WHEN v_cur%NOTFOUND;
                IF NOT v_first THEN p(v_buf || ','); END IF;
                v_buf := '    {"name": ' || jstr(v_sname) ||
                         ', "last_number": ' || TO_CHAR(v_last, 'FM99999999999999999990') ||
                         ', "increment_by": ' || TO_CHAR(v_inc, 'FM99999999999999999990') || '}';
                v_first := FALSE;
            END LOOP;
            CLOSE v_cur;
            IF NOT v_first THEN p(v_buf); END IF;
        END;
        p('  ]');
        p('}');
    END IF;
END;
/

EXIT
