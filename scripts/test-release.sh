#!/usr/bin/env bash
set -euo pipefail
root="$(cd "$(dirname "${BASH_SOURCE[0]}")/.." && pwd)"
cd "$root"
if [[ -x "$root/.dotnet/dotnet" ]]; then export PATH="$root/.dotnet:$PATH"; fi
export DOTNET_CLI_TELEMETRY_OPTOUT=1 DOTNET_GENERATE_ASPNET_CERTIFICATE=false
[[ "${DOCKER_HOST:-$(docker context inspect --format '{{.Endpoints.docker.Host}}')}" == unix://* && -z "${DOCKER_CONTEXT:-}" ]] || { echo 'Local default Docker required.' >&2; exit 1; }
umask 077
temp="$(mktemp -d)"
project="privacy-pipe-release-test-$(openssl rand -hex 8)"
version=0.1.0-fixture.1
image="privacy-pipe-core:$version"
export PRIVACYPIPE_RUNTIME_UID="$(id -u)" PRIVACYPIPE_RUNTIME_GID="$(id -g)"
[[ "$PRIVACYPIPE_RUNTIME_UID" != 0 ]] || { echo 'Run as a non-root host user.' >&2; exit 1; }
export PRIVACYPIPE_DB_SECRET_DIRECTORY="$temp/db" PRIVACYPIPE_AUTH_DIRECTORY="$temp/auth" PRIVACYPIPE_KEY_DIRECTORY="$temp/keys"
export PRIVACYPIPE_DB_ADMIN_PASSWORD_FILE="$temp/admin" PRIVACYPIPE_DB_APP_PASSWORD_FILE="$temp/db/app"
export PRIVACYPIPE_OPERATOR_ID="$(uuidgen)" PRIVACYPIPE_ACTIVE_KEY_VERSION=1
export PRIVACYPIPE_DB_PORT=0
unset PRIVACYPIPE_SERVICE_ID PRIVACYPIPE_SERVICE_TOKEN_FILE PRIVACYPIPE_MCP_ID PRIVACYPIPE_MCP_TOKEN_FILE PRIVACYPIPE_MCP_PROFILE_ID
unset PRIVACYPIPE_DELETION_MANIFEST_DIRECTORY PRIVACYPIPE_DELETION_MANIFEST_KEY_FILE PRIVACYPIPE_BACKUP_DAYS
src=(docker compose --env-file /dev/null --project-name "$project-src" -f deploy/compose.yaml)
dst=(docker compose --env-file /dev/null --project-name "$project-dst" -f deploy/compose.yaml)
app=(docker compose --env-file /dev/null --project-name "$project-app" -f deploy/release/compose.yaml)
cleanup() {
  local status=$?
  trap - EXIT
  "${app[@]}" down --remove-orphans || status=1
  "${dst[@]}" down --volumes --remove-orphans || status=1
  "${src[@]}" down --volumes --remove-orphans || status=1
  rm -rf -- "$temp"
  exit "$status"
}
# select an unused ephemeral local port, never reach an existing API.
export PRIVACYPIPE_API_PORT="$(python3 - <<'PY'
import socket
with socket.socket() as s:
    s.bind(('127.0.0.1', 0))
    print(s.getsockname()[1])
PY
)"
trap cleanup EXIT
trap 'exit 130' INT
trap 'exit 143' TERM
mkdir "$temp"/{db,auth,keys,backup}
openssl rand -hex 32 > "$temp/admin"
openssl rand -hex 32 > "$temp/db/app"
chmod 0444 "$temp/admin" "$temp/db/app"
openssl rand -hex 32 > "$temp/auth/operator.token"
openssl rand 32 > "$temp/keys/key-v1.bin"
openssl rand 32 > "$temp/backup/key"
# Pinned local images only; no publish/remote deployment or test volumes outside this invocation.
docker image inspect "$image" "privacy-pipe-browser:$version" >/dev/null
for candidate in "$image" "privacy-pipe-browser:$version"; do
  [[ "$(docker image inspect "$candidate" --format '{{index .Config.Labels "org.opencontainers.image.licenses"}}')" == Apache-2.0 ]]
done
docker run --rm --network none --entrypoint sh "$image" -c '
  for component in api worker cli mcp recovery; do
    test -s "/app/$component/LICENSE" && test -s "/app/$component/NOTICE" || exit 1
  done
'
docker run --rm --network none --entrypoint sh "privacy-pipe-browser:$version" -c 'test -s /app/LICENSE && test -s /app/NOTICE'
"${src[@]}" up -d --wait --pull never
port_for() {
  local addr
  addr="$("$@" port db 5432)"
  [[ "$addr" == 127.0.0.1:* ]]
  export PRIVACYPIPE_DB_PORT="${addr##*:}"
}
port_for "${src[@]}"
"${app[@]}" config --quiet
# Prior schema fixture, not a claimed previously released binary.
dotnet tool restore
dotnet ef database update 20261210013610_FixtureNotificationDigests --project src/PrivacyPipe.Infrastructure --configuration Release --no-build
"${src[@]}" exec -T db psql -U postgres -d privacypipe -v ON_ERROR_STOP=1 -c 'UPDATE privacypipe.policy_pauses SET "Paused" = true WHERE "Target" = '\'''\'';'
# Preserve an encrypted archive of the prior schema; no unencrypted file on host.
recover=(docker run --rm -i --network none --user "$PRIVACYPIPE_RUNTIME_UID:$PRIVACYPIPE_RUNTIME_GID" --read-only --cap-drop ALL --security-opt no-new-privileges -v "$temp/backup:/backup:ro" -e PRIVACYPIPE_BACKUP_KEY_FILE=/backup/key --entrypoint dotnet "$image" /app/recovery/PrivacyPipe.Recovery.dll)
"${src[@]}" exec -T db pg_dump -U postgres -d privacypipe --schema=privacypipe --format=custom --no-acl | "${recover[@]}" seal-database > "$temp/prior.ppb"
[[ -s "$temp/prior.ppb" ]]
# The API must refuse a stale schema; run without automatic restart and with bounded timeout.
if timeout 20s "${app[@]}" run --rm --no-deps api; then echo 'Stale API schema accepted.' >&2; exit 1; else [[ "$?" == 1 ]] || exit 1; fi
"${app[@]}" run --rm --no-deps api --migrate
"${app[@]}" up -d --pull never api
cli=(docker run --rm --network host --user "$PRIVACYPIPE_RUNTIME_UID:$PRIVACYPIPE_RUNTIME_GID" --read-only --cap-drop ALL --security-opt no-new-privileges
  -v "$temp/auth:/auth:ro" -e PRIVACYPIPE_CLI_TOKEN_FILE=/auth/operator.token -e PRIVACYPIPE_API_PORT --entrypoint dotnet "$image" /app/cli/PrivacyPipe.Cli.dll)
wait_for_api() {
  local result
  for i in {1..20}; do
    if result="$("${cli[@]}" status)"; then printf '%s\n' "$result"; return 0; fi
    sleep 1
  done
  return 1
}
wait_for_api | python3 -c 'import json,sys;x=json.load(sys.stdin);assert x["globallyPaused"] and x["dryRun"] and not x["outboundEnabled"]'
curl --fail --silent --max-time 5 "http://127.0.0.1:$PRIVACYPIPE_API_PORT/" | grep -q 'id="app"'
"${cli[@]}" overview | python3 -c 'import json,sys;assert json.load(sys.stdin)["counts"]["profiles"] == 0'
"${app[@]}" stop api
# Restore prior fixture schema into distinct fresh database, never downgrade original.
export PRIVACYPIPE_DB_PORT=0
"${dst[@]}" up -d --wait --pull never
port_for "${dst[@]}"
[[ "$("${src[@]}" ps -q db)" != "$("${dst[@]}" ps -q db)" ]]
"${recover[@]}" open-database < "$temp/prior.ppb" | "${dst[@]}" exec -T db pg_restore -U postgres -d privacypipe --clean --if-exists --single-transaction --exit-on-error --no-acl
[[ "$("${dst[@]}" exec -T db psql -U postgres -d privacypipe -Atc 'SELECT "Paused" FROM privacypipe.policy_pauses WHERE "Target" = '\'''\'';')" == t ]]
"${app[@]}" run --rm --no-deps api --migrate
"${app[@]}" up -d --force-recreate --pull never api
wait_for_api | python3 -c 'import json,sys;assert json.load(sys.stdin)["globallyPaused"]'
# Clean install into a fresh, separately provisioned volume (after previous restore check).
"${app[@]}" stop api
"${dst[@]}" down --volumes
export PRIVACYPIPE_DB_PORT=0
"${dst[@]}" up -d --wait --pull never
port_for "${dst[@]}"
"${app[@]}" run --rm --no-deps api --migrate
"${app[@]}" up -d --force-recreate --pull never api
wait_for_api | python3 -c 'import json,sys;x=json.load(sys.stdin);assert not x["globallyPaused"] and x["dryRun"] and not x["outboundEnabled"] and x["workers"][2]["observation"] == 2'
# Optional browser receives only one fictional task, with no network, operator token or DB mount.
expiry="$(date -u -d '+2 minutes' +%Y-%m-%dT%H:%M:%SZ)"
result="$(printf '{"Id":"%s","Scenario":1,"SessionReference":"%s","ExpiresAt":"%s"}' "$(uuidgen)" "$(uuidgen)" "$expiry" |
  "${app[@]}" --profile browser run --rm --no-deps -T browser)"
[[ "$result" == 1 ]]
echo 'Release images: clean install, prior fixture upgrade, encrypted prior-schema restore and re-upgrade, CLI, dashboard and offline browser passed.'
