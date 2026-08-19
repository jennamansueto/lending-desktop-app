#!/usr/bin/env bash
# Regenerates the Oracle checksum baseline for the LENDING schema.
#
#   ./database/checks/run-checks.sh                 # write baseline files in place
#   ./database/checks/run-checks.sh --stdout json   # print the JSON report only
#   ./database/checks/run-checks.sh --stdout rows    # print the per-row report only
#
# Requires the lending-oracle container from docker-compose.yml to be running and
# seeded (`docker compose up -d && ./database/setup-db.sh`). The repo's database/
# directory is mounted read-only at /database inside the container, so the SQL is
# executed straight from the working tree.
#
# Output is byte-stable: the report contains no timestamps and no row ordering
# that is not pinned by an ORDER BY on the primary key.
set -euo pipefail

CONTAINER="${LENDING_ORACLE_CONTAINER:-lending-oracle}"
CONNECT="${LENDING_ORACLE_CONNECT:-lending/lending_pw_2014@//localhost:1521/FREEPDB1}"
HERE="$(cd "$(dirname "${BASH_SOURCE[0]}")" && pwd)"

run_mode() {
  # $1 = json | rows
  docker exec -i "$CONTAINER" sqlplus -s "$CONNECT" \
    "@/database/checks/checksum_oracle.sql" "$1" \
    | tr -d '\r' \
    | sed '/^[[:space:]]*$/d'
}

if [ "${1:-}" = "--stdout" ]; then
  run_mode "${2:?mode required: json|rows}"
  exit 0
fi

run_mode json > "$HERE/baseline-oracle.json"
run_mode rows > "$HERE/baseline-oracle-rows.tsv"
echo "wrote $HERE/baseline-oracle.json"
echo "wrote $HERE/baseline-oracle-rows.tsv"
