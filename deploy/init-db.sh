#!/usr/bin/env bash
set -euo pipefail

# This script runs once, during initialization of a new database volume.
# Use psql's quoted variables and read secrets from files, not command-line arguments.
export PRIVACYPIPE_APP_PASSWORD
PRIVACYPIPE_APP_PASSWORD="$(cat /run/secrets/db_app)"
if [[ -z "$PRIVACYPIPE_APP_PASSWORD" ]]; then
  echo "Missing database application password." >&2
  exit 1
fi

psql --no-password --set=ON_ERROR_STOP=1 --username "$POSTGRES_USER" --dbname "$POSTGRES_DB" <<'SQL'
\getenv app_password PRIVACYPIPE_APP_PASSWORD
\getenv app_role PRIVACYPIPE_DB_ROLE
\getenv app_database POSTGRES_DB
BEGIN;
SET LOCAL log_statement = 'none';
SET LOCAL log_min_error_statement = 'panic';
CREATE ROLE :"app_role" LOGIN NOSUPERUSER NOCREATEDB NOCREATEROLE NOINHERIT NOREPLICATION NOBYPASSRLS PASSWORD :'app_password';
REVOKE ALL ON DATABASE :"app_database" FROM PUBLIC;
GRANT CONNECT ON DATABASE :"app_database" TO :"app_role";
REVOKE CONNECT ON DATABASE postgres, template1 FROM PUBLIC;
REVOKE ALL ON SCHEMA public FROM PUBLIC;
CREATE SCHEMA privacypipe AUTHORIZATION :"app_role";
COMMIT;
SQL
unset PRIVACYPIPE_APP_PASSWORD
