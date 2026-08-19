#!/usr/bin/env bash
# Runs the Oracle data checksum baseline and writes a report file.
#
# The report is deterministic: it contains no timestamps, no hostnames and no
# session-dependent formatting, so two runs against the same data produce a
# byte-identical file (verify with `diff` or `md5sum`).
#
# Usage (from the repo root, after `docker compose up -d && ./database/setup-db.sh`):
#   ./database/checks/run-checks.sh                       # writes database/checks/baseline-oracle.txt
#   ./database/checks/run-checks.sh /tmp/run2.txt         # writes to an explicit path
#
# Env overrides:
#   ORACLE_CONTAINER (default lending-oracle)
#   ORACLE_CONN      (default lending/lending_pw_2014@//localhost:1521/FREEPDB1)
set -euo pipefail

CONTAINER="${ORACLE_CONTAINER:-lending-oracle}"
CONN="${ORACLE_CONN:-lending/lending_pw_2014@//localhost:1521/FREEPDB1}"

script_dir="$(cd "$(dirname "${BASH_SOURCE[0]}")" && pwd)"
out_file="${1:-$script_dir/baseline-oracle.txt}"

if ! docker ps --format '{{.Names}}' | grep -qx "$CONTAINER"; then
  echo "error: container '$CONTAINER' is not running; start it with 'docker compose up -d'" >&2
  exit 1
fi

tmp_file="$(mktemp)"
trap 'rm -f "$tmp_file"' EXIT

# The compose file mounts ./database at /database inside the container.
if ! docker exec -i "$CONTAINER" sqlplus -s "$CONN" @/database/checks/checks-oracle.sql > "$tmp_file"; then
  echo "error: sqlplus failed; output was:" >&2
  cat "$tmp_file" >&2
  exit 1
fi

if grep -qE '^(ORA-|SP2-)' "$tmp_file"; then
  echo "error: Oracle reported an error:" >&2
  grep -E '^(ORA-|SP2-)' "$tmp_file" >&2
  exit 1
fi

if ! grep -q '^# END OF BASELINE$' "$tmp_file"; then
  echo "error: baseline output is truncated (missing end marker)" >&2
  exit 1
fi

# Normalize: strip trailing whitespace and blank lines that sqlplus emits between
# statements, so the report depends only on the data.
sed -e 's/[[:space:]]*$//' -e '/^$/d' "$tmp_file" > "$out_file"

echo "wrote $out_file ($(wc -l < "$out_file") lines, md5 $(md5sum < "$out_file" | cut -d' ' -f1))"
