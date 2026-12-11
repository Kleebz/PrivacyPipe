#!/bin/sh
set -eu
export POSTGRES_PWD
POSTGRES_PWD="$(cat /run/secrets/temporal_db_role)"
case "$POSTGRES_PWD" in *[!a-f0-9]*|'') echo 'Invalid database secret format.' >&2; exit 1;; esac
[ "${#POSTGRES_PWD}" -eq 64 ] || exit 1
exec /etc/temporal/entrypoint.sh
