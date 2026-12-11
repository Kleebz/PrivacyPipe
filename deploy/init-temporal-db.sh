#!/usr/bin/env bash
set -euo pipefail
export TEMPORAL_ROLE_PASSWORD
TEMPORAL_ROLE_PASSWORD="$(cat /run/secrets/temporal_db_role)"
[[ "$TEMPORAL_ROLE_PASSWORD" =~ ^[a-f0-9]{64}$ ]] || { echo 'Invalid database secret format.' >&2; exit 1; }
psql --no-password --set=ON_ERROR_STOP=1 --username "$POSTGRES_USER" --dbname postgres <<'SQL'
\getenv role_password TEMPORAL_ROLE_PASSWORD
SET log_statement = 'none';
SET log_min_error_statement = 'panic';
CREATE ROLE temporal_runtime LOGIN NOSUPERUSER NOCREATEDB NOCREATEROLE NOINHERIT NOREPLICATION NOBYPASSRLS PASSWORD :'role_password';
CREATE DATABASE temporal OWNER temporal_runtime;
CREATE DATABASE temporal_visibility OWNER temporal_runtime;
REVOKE CONNECT ON DATABASE postgres, template1, temporal, temporal_visibility FROM PUBLIC;
GRANT CONNECT ON DATABASE temporal, temporal_visibility TO temporal_runtime;
SQL
unset TEMPORAL_ROLE_PASSWORD
