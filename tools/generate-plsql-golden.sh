#!/usr/bin/env bash
# Captures golden records for the in-database servicing rules by executing the
# REAL stored functions in PKG_LENDING against the dockerized Oracle instance.
# The outputs are what the actual PL/SQL returns — not a re-implementation.
#
# Rule covered: BR-SVC-001 PKG_LENDING.CALC_LATE_FEE (database/plsql/pkg_lending.sql)
#   10-day grace period; then ROUND(payment * 5%, 2), minimum $25, capped at $150.
#
# Prerequisites (from the repo root):
#   docker compose up -d
#   ./database/setup-db.sh
#
# Usage: ./tools/generate-plsql-golden.sh [outputDir]   (default: parity/golden)
set -euo pipefail

OUT_DIR="${1:-parity/golden}"
OUT_FILE="$OUT_DIR/BR-SVC-001_late_fee.json"
mkdir -p "$OUT_DIR"

# Case matrix — boundaries only, everything else is representative:
#   daysLate:  10 vs 11 is the grace boundary (<= 10 returns 0).
#   paymentAmt: around $500 (5% = $25 minimum) and $3,000 (5% = $150 cap),
#   including rounding-edge values 499.89/499.99 and 3000.01/3000.10.
RAW=$(docker exec -i lending-oracle sqlplus -s lending/lending_pw_2014@//localhost:1521/FREEPDB1 <<'EOF'
WHENEVER SQLERROR EXIT SQL.SQLCODE
SET SERVEROUTPUT ON SIZE UNLIMITED
SET FEEDBACK OFF
SET HEADING OFF
DECLARE
    TYPE t_num_tab IS TABLE OF NUMBER;
    v_payments t_num_tab := t_num_tab(
        100, 400, 499.89, 499.99, 500, 500.01, 1000,
        2999.99, 3000, 3000.01, 3000.10, 3001, 5000, 20000);
    v_days t_num_tab := t_num_tab(0, 1, 9, 10, 11, 12, 30, 90);
    v_fee NUMBER;
BEGIN
    FOR d IN 1 .. v_days.COUNT LOOP
        FOR p IN 1 .. v_payments.COUNT LOOP
            v_fee := PKG_LENDING.CALC_LATE_FEE(v_payments(p), v_days(d));
            DBMS_OUTPUT.PUT_LINE('REC|'
                || TO_CHAR(v_payments(p), 'FM99999990.00') || '|'
                || TO_CHAR(v_days(d)) || '|'
                || TO_CHAR(v_fee, 'FM99999990.00'));
        END LOOP;
    END LOOP;
END;
/
EXIT
EOF
)

echo "$RAW" | grep '^REC|' | awk -F'|' '
BEGIN { print "[" }
{
    if (NR > 1) print "  },"
    print "  {"
    print "    \"ruleId\": \"BR-SVC-001\","
    print "    \"input\": {"
    printf "      \"paymentAmt\": %s,\n", $2
    printf "      \"daysLate\": %s\n", $3
    print "    },"
    printf "    \"expected\": %s\n", $4
}
END { print "  }"; print "]" }
' > "$OUT_FILE"

COUNT=$(grep -c '"ruleId"' "$OUT_FILE")
echo "  wrote $OUT_FILE ($COUNT records, executed against the live PKG_LENDING package)"
