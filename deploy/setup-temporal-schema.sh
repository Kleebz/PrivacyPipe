#!/bin/sh
set -eu
export SQL_PASSWORD
SQL_PASSWORD="$(cat /run/secrets/temporal_db_role)"
case "$SQL_PASSWORD" in *[!a-f0-9]*|'') echo 'Invalid database secret format.' >&2; exit 1;; esac
[ "${#SQL_PASSWORD}" -eq 64 ] || exit 1
for database in temporal temporal_visibility; do
    schema=temporal
    [ "$database" != temporal_visibility ] || schema=visibility
    temporal-sql-tool --plugin postgres12 --ep temporal-db --port 5432 --user temporal_runtime --db "$database" setup-schema -v 0.0
    temporal-sql-tool --plugin postgres12 --ep temporal-db --port 5432 --user temporal_runtime --db "$database" update-schema -d "/etc/temporal/schema/postgresql/v12/$schema/versioned"
done
unset SQL_PASSWORD
