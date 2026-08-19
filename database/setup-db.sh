#!/usr/bin/env bash
# Initializes the LENDING schema inside the running lending-oracle container.
# Usage: ./database/setup-db.sh   (run from the repo root after `docker compose up -d`)
set -euo pipefail

run_sql() {
  docker exec -i lending-oracle sqlplus -s lending/lending_pw_2014@//localhost:1521/FREEPDB1 <<EOF
WHENEVER SQLERROR EXIT SQL.SQLCODE
SET DEFINE OFF
@/database/$1
EXIT
EOF
}

echo "Waiting for Oracle to be healthy..."
until [ "$(docker inspect -f '{{.State.Health.Status}}' lending-oracle)" = "healthy" ]; do
  sleep 5
done

echo "Creating schema..."
run_sql schema.sql
echo "Installing PL/SQL packages..."
run_sql plsql/pkg_lending.sql
echo "Seeding data..."
run_sql seed/seed_data.sql
run_sql seed/generate_schedules.sql
echo "Done. LENDING schema ready on localhost:1521/FREEPDB1."
