-- Dumps the LENDING schema structure straight from the Oracle data dictionary.
-- Read-only; used to (re)generate docs/data-profile.md.
-- Usage: docker exec -i lending-oracle sqlplus -s lending/lending_pw_2014@//localhost:1521/FREEPDB1 @/database/checks/profile-dictionary.sql

SET PAGESIZE 0
SET LINESIZE 4000
SET LONG 100000
SET LONGCHUNKSIZE 100000
SET FEEDBACK OFF
SET HEADING OFF
SET TRIMSPOOL ON
SET TRIMOUT ON
SET VERIFY OFF
SET ECHO OFF
SET DEFINE OFF

PROMPT ## TABLES
SELECT 'TABLE|' || table_name || '|' || tablespace_name || '|' || logging || '|' || partitioned
  FROM user_tables ORDER BY table_name;

PROMPT ## COLUMNS
SELECT 'COL|' || table_name || '|' || column_id || '|' || column_name || '|' || data_type || '|' ||
       data_length || '|' || NVL(TO_CHAR(data_precision), '-') || '|' || NVL(TO_CHAR(data_scale), '-') || '|' ||
       nullable || '|' || NVL(char_used, '-') || '|' || NVL(TO_CHAR(char_length), '-') || '|' ||
       CASE WHEN default_length IS NULL THEN 'NO_DEFAULT' ELSE 'HAS_DEFAULT' END
  FROM user_tab_columns ORDER BY table_name, column_id;

PROMPT ## COLUMN_DEFAULTS
SELECT 'DEFAULT|' || table_name || '|' || column_name || '|', data_default
  FROM user_tab_columns WHERE default_length IS NOT NULL ORDER BY table_name, column_id;

PROMPT ## CONSTRAINTS
SELECT 'CONS|' || c.table_name || '|' || c.constraint_name || '|' || c.constraint_type || '|' ||
       NVL(c.search_condition_vc, '-') || '|' || NVL(c.r_constraint_name, '-') || '|' ||
       c.status || '|' || NVL(c.deferrable, '-') || '|' || NVL(c.validated, '-') || '|' || NVL(c.delete_rule, '-')
  FROM user_constraints c ORDER BY c.table_name, c.constraint_type, c.constraint_name;

PROMPT ## CONSTRAINT_COLUMNS
SELECT 'CONSCOL|' || cc.table_name || '|' || cc.constraint_name || '|' || cc.position || '|' || cc.column_name
  FROM user_cons_columns cc ORDER BY cc.table_name, cc.constraint_name, cc.position;

PROMPT ## INDEXES
SELECT 'IDX|' || i.table_name || '|' || i.index_name || '|' || i.index_type || '|' || i.uniqueness
  FROM user_indexes i ORDER BY i.table_name, i.index_name;

PROMPT ## INDEX_COLUMNS
SELECT 'IDXCOL|' || ic.table_name || '|' || ic.index_name || '|' || ic.column_position || '|' ||
       ic.column_name || '|' || ic.descend
  FROM user_ind_columns ic ORDER BY ic.table_name, ic.index_name, ic.column_position;

PROMPT ## SEQUENCES
SELECT 'SEQ|' || sequence_name || '|' || min_value || '|' || max_value || '|' || increment_by || '|' ||
       cycle_flag || '|' || order_flag || '|' || cache_size || '|' || last_number
  FROM user_sequences ORDER BY sequence_name;

PROMPT ## TRIGGERS
SELECT 'TRG|' || trigger_name || '|' || trigger_type || '|' || triggering_event || '|' ||
       table_name || '|' || status
  FROM user_triggers ORDER BY trigger_name;

PROMPT ## VIEWS
SELECT 'VIEW|' || view_name FROM user_views ORDER BY view_name;

PROMPT ## PLSQL_OBJECTS
SELECT 'PLSQL|' || object_type || '|' || object_name || '|' || status
  FROM user_objects
 WHERE object_type IN ('PACKAGE', 'PACKAGE BODY', 'PROCEDURE', 'FUNCTION', 'TYPE')
 ORDER BY object_type, object_name;

PROMPT ## IDENTITY_COLUMNS
SELECT 'IDENT|' || table_name || '|' || column_name || '|' || generation_type
  FROM user_tab_identity_cols ORDER BY table_name, column_name;

PROMPT ## ROW_COUNTS
SELECT 'ROWS|BORROWER|'         || COUNT(*) FROM BORROWER
UNION ALL SELECT 'ROWS|LOAN|'              || COUNT(*) FROM LOAN
UNION ALL SELECT 'ROWS|LOAN_APPLICATION|'  || COUNT(*) FROM LOAN_APPLICATION
UNION ALL SELECT 'ROWS|PAYMENT|'           || COUNT(*) FROM PAYMENT
UNION ALL SELECT 'ROWS|PAYMENT_SCHEDULE|'  || COUNT(*) FROM PAYMENT_SCHEDULE
ORDER BY 1;

EXIT
