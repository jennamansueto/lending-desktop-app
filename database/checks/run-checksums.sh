#!/usr/bin/env bash
# Runs database/checks/checksums.sql against the lending-oracle container and
# writes database/checks/baseline.json (stable key order, no timestamps, so the
# file is byte-identical across runs on identical data).
#
# Usage (from anywhere):
#   bash database/checks/run-checksums.sh            # rewrite baseline.json
#   bash database/checks/run-checksums.sh --check    # verify, do not write
#   bash database/checks/run-checksums.sh --stdout   # print JSON, do not write
#
# Requires: the Oracle container from docker-compose.yml running and seeded
# (`docker compose up -d && ./database/setup-db.sh`), plus python3.
set -euo pipefail

CONTAINER="${LENDING_ORACLE_CONTAINER:-lending-oracle}"
CONNECT="${LENDING_ORACLE_CONNECT:-lending/lending_pw_2014@//localhost:1521/FREEPDB1}"
HERE="$(cd "$(dirname "${BASH_SOURCE[0]}")" && pwd)"
OUT="$HERE/baseline.json"

MODE="write"
case "${1:-}" in
  --check)  MODE="check" ;;
  --stdout) MODE="stdout" ;;
  "")       ;;
  *) echo "unknown argument: $1" >&2; exit 2 ;;
esac

if ! docker ps --format '{{.Names}}' | grep -qx "$CONTAINER"; then
  echo "error: container '$CONTAINER' is not running (docker compose up -d)" >&2
  exit 1
fi

raw="$(docker exec -i "$CONTAINER" sqlplus -S "$CONNECT" < "$HERE/checksums.sql")"

json="$(printf '%s\n' "$raw" | python3 "$HERE/to-json.py")"

case "$MODE" in
  stdout) printf '%s\n' "$json" ;;
  check)
    if [ ! -f "$OUT" ]; then echo "error: $OUT does not exist" >&2; exit 1; fi
    if printf '%s\n' "$json" | diff -u "$OUT" - >/dev/null; then
      echo "baseline.json matches the live database."
    else
      echo "baseline.json DIFFERS from the live database:" >&2
      printf '%s\n' "$json" | diff -u "$OUT" - >&2 || true
      exit 1
    fi ;;
  write)
    printf '%s\n' "$json" > "$OUT"
    echo "wrote $OUT" ;;
esac
