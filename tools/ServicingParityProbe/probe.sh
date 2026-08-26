#!/usr/bin/env bash
# Captures runtime (E6) evidence for the servicing rules that live inside PKG_LENDING.
#
# Usage: ./tools/ServicingParityProbe/probe.sh   (run from the repo root, after
#        `docker compose up -d` and `./database/setup-db.sh`)
#
# Writes discovery/runtime-probe.csv, which the discovery pipeline turns into golden
# records and into the runtime-evidence artifact.
set -euo pipefail

CONTAINER="${LENDING_ORACLE_CONTAINER:-lending-oracle}"
DB_USER="${LENDING_DB_USER:-lending}"
DB_PASSWORD="${LENDING_DB_PASSWORD:-lending_pw_2014}"
DB_SERVICE="${LENDING_DB_SERVICE:-//localhost:1521/FREEPDB1}"
OUT="${1:-discovery/runtime-probe.csv}"

mkdir -p "$(dirname "$OUT")"

{
  echo "routine|input|result"
  docker exec -i "$CONTAINER" sqlplus -s "${DB_USER}/${DB_PASSWORD}@${DB_SERVICE}" \
    < tools/ServicingParityProbe/probe.sql | grep -E '^(CALC_LATE_FEE|GET_PAYOFF_AMOUNT)\|'
} > "$OUT"

echo "wrote $OUT ($(($(wc -l < "$OUT") - 1)) cases)"
