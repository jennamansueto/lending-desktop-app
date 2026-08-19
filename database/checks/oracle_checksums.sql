-- oracle_checksums.sql
-- Emits a machine-readable (CSV) checksum report for every LENDING table.
-- Used as the Oracle side of the Oracle -> Postgres data-migration parity checks.
--
-- Conventions (mirror these on the Postgres side):
--   * ROW_COUNT             : COUNT(*)
--   * numeric columns       : SUM(col)                    (metric = SUM)
--   * text (VARCHAR2) cols  : SUM(ORA_HASH(col))          (metric = SUM_ORA_HASH)
--   * date columns          : SUM(ORA_HASH(TO_CHAR(col,'YYYY-MM-DD"T"HH24:MI:SS')))
--                                                         (metric = SUM_ORA_HASH_ISO)
--   NULL values contribute nothing to the sums (SQL SUM semantics); a table
--   with 0 rows reports empty values for column metrics.
--
-- Run:
--   docker exec -i lending-oracle sqlplus -s lending/lending_pw_2014@//localhost:1521/FREEPDB1 \
--     @/database/checks/oracle_checksums.sql > database/checks/baseline_oracle_checksums.csv
--
-- Output CSV columns: TABLE_NAME,COLUMN_NAME,METRIC,VALUE

SET PAGESIZE 0
SET LINESIZE 400
SET FEEDBACK OFF
SET HEADING OFF
SET TRIMSPOOL ON
SET TRIMOUT ON
SET VERIFY OFF
SET ECHO OFF
SET TAB OFF
SET NUMWIDTH 38

PROMPT TABLE_NAME,COLUMN_NAME,METRIC,VALUE

-- ============================= BORROWER =============================
SELECT 'BORROWER,*,ROW_COUNT,'                 || COUNT(*)                                                              FROM BORROWER;
SELECT 'BORROWER,BORROWER_ID,SUM,'             || TO_CHAR(SUM(BORROWER_ID))                                             FROM BORROWER;
SELECT 'BORROWER,LEGAL_NAME,SUM_ORA_HASH,'     || TO_CHAR(SUM(ORA_HASH(LEGAL_NAME)))                                    FROM BORROWER;
SELECT 'BORROWER,TAX_ID,SUM_ORA_HASH,'         || TO_CHAR(SUM(ORA_HASH(TAX_ID)))                                        FROM BORROWER;
SELECT 'BORROWER,CREDIT_SCORE,SUM,'            || TO_CHAR(SUM(CREDIT_SCORE))                                            FROM BORROWER;
SELECT 'BORROWER,DEPOSIT_BALANCE,SUM,'         || TO_CHAR(SUM(DEPOSIT_BALANCE))                                         FROM BORROWER;
SELECT 'BORROWER,YEARS_IN_BUSINESS,SUM,'       || TO_CHAR(SUM(YEARS_IN_BUSINESS))                                       FROM BORROWER;
SELECT 'BORROWER,CREATED_AT,SUM_ORA_HASH_ISO,' || TO_CHAR(SUM(ORA_HASH(TO_CHAR(CREATED_AT,'YYYY-MM-DD"T"HH24:MI:SS')))) FROM BORROWER;

-- ========================= LOAN_APPLICATION =========================
SELECT 'LOAN_APPLICATION,*,ROW_COUNT,'                 || COUNT(*)                                                              FROM LOAN_APPLICATION;
SELECT 'LOAN_APPLICATION,APP_ID,SUM,'                  || TO_CHAR(SUM(APP_ID))                                                  FROM LOAN_APPLICATION;
SELECT 'LOAN_APPLICATION,BORROWER_ID,SUM,'             || TO_CHAR(SUM(BORROWER_ID))                                             FROM LOAN_APPLICATION;
SELECT 'LOAN_APPLICATION,PRODUCT_TYPE,SUM_ORA_HASH,'   || TO_CHAR(SUM(ORA_HASH(PRODUCT_TYPE)))                                  FROM LOAN_APPLICATION;
SELECT 'LOAN_APPLICATION,AMOUNT,SUM,'                  || TO_CHAR(SUM(AMOUNT))                                                  FROM LOAN_APPLICATION;
SELECT 'LOAN_APPLICATION,TERM_MONTHS,SUM,'             || TO_CHAR(SUM(TERM_MONTHS))                                             FROM LOAN_APPLICATION;
SELECT 'LOAN_APPLICATION,CREDIT_SCORE,SUM,'            || TO_CHAR(SUM(CREDIT_SCORE))                                            FROM LOAN_APPLICATION;
SELECT 'LOAN_APPLICATION,DTI,SUM,'                     || TO_CHAR(SUM(DTI))                                                     FROM LOAN_APPLICATION;
SELECT 'LOAN_APPLICATION,LTV,SUM,'                     || TO_CHAR(SUM(LTV))                                                     FROM LOAN_APPLICATION;
SELECT 'LOAN_APPLICATION,STATUS,SUM_ORA_HASH,'         || TO_CHAR(SUM(ORA_HASH(STATUS)))                                        FROM LOAN_APPLICATION;
SELECT 'LOAN_APPLICATION,CREATED_AT,SUM_ORA_HASH_ISO,' || TO_CHAR(SUM(ORA_HASH(TO_CHAR(CREATED_AT,'YYYY-MM-DD"T"HH24:MI:SS')))) FROM LOAN_APPLICATION;

-- =============================== LOAN ===============================
SELECT 'LOAN,*,ROW_COUNT,'                  || COUNT(*)                                                               FROM LOAN;
SELECT 'LOAN,LOAN_ID,SUM,'                  || TO_CHAR(SUM(LOAN_ID))                                                  FROM LOAN;
SELECT 'LOAN,APP_ID,SUM,'                   || TO_CHAR(SUM(APP_ID))                                                   FROM LOAN;
SELECT 'LOAN,BORROWER_ID,SUM,'              || TO_CHAR(SUM(BORROWER_ID))                                              FROM LOAN;
SELECT 'LOAN,PRODUCT_TYPE,SUM_ORA_HASH,'    || TO_CHAR(SUM(ORA_HASH(PRODUCT_TYPE)))                                   FROM LOAN;
SELECT 'LOAN,PRINCIPAL,SUM,'                || TO_CHAR(SUM(PRINCIPAL))                                                FROM LOAN;
SELECT 'LOAN,ANNUAL_RATE,SUM,'              || TO_CHAR(SUM(ANNUAL_RATE))                                              FROM LOAN;
SELECT 'LOAN,TERM_MONTHS,SUM,'              || TO_CHAR(SUM(TERM_MONTHS))                                              FROM LOAN;
SELECT 'LOAN,ORIG_FEE,SUM,'                 || TO_CHAR(SUM(ORIG_FEE))                                                 FROM LOAN;
SELECT 'LOAN,FUNDED_DATE,SUM_ORA_HASH_ISO,' || TO_CHAR(SUM(ORA_HASH(TO_CHAR(FUNDED_DATE,'YYYY-MM-DD"T"HH24:MI:SS')))) FROM LOAN;
SELECT 'LOAN,STATUS,SUM_ORA_HASH,'          || TO_CHAR(SUM(ORA_HASH(STATUS)))                                         FROM LOAN;

-- ========================= PAYMENT_SCHEDULE =========================
SELECT 'PAYMENT_SCHEDULE,*,ROW_COUNT,'                || COUNT(*)                                                            FROM PAYMENT_SCHEDULE;
SELECT 'PAYMENT_SCHEDULE,LOAN_ID,SUM,'                || TO_CHAR(SUM(LOAN_ID))                                               FROM PAYMENT_SCHEDULE;
SELECT 'PAYMENT_SCHEDULE,PERIOD_NO,SUM,'              || TO_CHAR(SUM(PERIOD_NO))                                             FROM PAYMENT_SCHEDULE;
SELECT 'PAYMENT_SCHEDULE,DUE_DATE,SUM_ORA_HASH_ISO,'  || TO_CHAR(SUM(ORA_HASH(TO_CHAR(DUE_DATE,'YYYY-MM-DD"T"HH24:MI:SS')))) FROM PAYMENT_SCHEDULE;
SELECT 'PAYMENT_SCHEDULE,PAYMENT_AMT,SUM,'            || TO_CHAR(SUM(PAYMENT_AMT))                                           FROM PAYMENT_SCHEDULE;
SELECT 'PAYMENT_SCHEDULE,INTEREST_AMT,SUM,'           || TO_CHAR(SUM(INTEREST_AMT))                                          FROM PAYMENT_SCHEDULE;
SELECT 'PAYMENT_SCHEDULE,PRINCIPAL_AMT,SUM,'          || TO_CHAR(SUM(PRINCIPAL_AMT))                                         FROM PAYMENT_SCHEDULE;
SELECT 'PAYMENT_SCHEDULE,BALANCE_AFTER,SUM,'          || TO_CHAR(SUM(BALANCE_AFTER))                                         FROM PAYMENT_SCHEDULE;

-- ============================= PAYMENT ==============================
SELECT 'PAYMENT,*,ROW_COUNT,'                 || COUNT(*)                                                             FROM PAYMENT;
SELECT 'PAYMENT,PAYMENT_ID,SUM,'              || TO_CHAR(SUM(PAYMENT_ID))                                             FROM PAYMENT;
SELECT 'PAYMENT,LOAN_ID,SUM,'                 || TO_CHAR(SUM(LOAN_ID))                                                FROM PAYMENT;
SELECT 'PAYMENT,PERIOD_NO,SUM,'               || TO_CHAR(SUM(PERIOD_NO))                                              FROM PAYMENT;
SELECT 'PAYMENT,PAID_DATE,SUM_ORA_HASH_ISO,'  || TO_CHAR(SUM(ORA_HASH(TO_CHAR(PAID_DATE,'YYYY-MM-DD"T"HH24:MI:SS')))) FROM PAYMENT;
SELECT 'PAYMENT,AMOUNT,SUM,'                  || TO_CHAR(SUM(AMOUNT))                                                 FROM PAYMENT;
SELECT 'PAYMENT,DAYS_LATE,SUM,'               || TO_CHAR(SUM(DAYS_LATE))                                              FROM PAYMENT;
SELECT 'PAYMENT,LATE_FEE,SUM,'                || TO_CHAR(SUM(LATE_FEE))                                               FROM PAYMENT;

EXIT
