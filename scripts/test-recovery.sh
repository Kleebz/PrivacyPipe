#!/usr/bin/env bash
set -euo pipefail
root="$(cd "$(dirname "${BASH_SOURCE[0]}")/.." && pwd)"
cd "$root"
if [[ -x "$root/.dotnet/dotnet" ]]; then export PATH="$root/.dotnet:$PATH"; fi
export DOTNET_CLI_TELEMETRY_OPTOUT=1 DOTNET_GENERATE_ASPNET_CERTIFICATE=false
endpoint="${DOCKER_HOST:-$(docker context inspect --format '{{.Endpoints.docker.Host}}')}"
[[ "$endpoint" == unix://* && -z "${DOCKER_CONTEXT:-}" ]] || { echo 'Use the local default Docker socket.' >&2; exit 1; }
umask 077
temp="$(mktemp -d)"
project="privacy-pipe-recovery-test-$(openssl rand -hex 8)"
source_compose=(docker compose --env-file /dev/null --project-name "$project-src" -f "$root/deploy/compose.yaml" -f "$root/deploy/compose.test.yaml")
target_compose=(docker compose --env-file /dev/null --project-name "$project-dst" -f "$root/deploy/compose.yaml" -f "$root/deploy/compose.test.yaml")
export PRIVACYPIPE_DB_ADMIN_PASSWORD_FILE="$temp/admin"
export PRIVACYPIPE_DB_APP_PASSWORD_FILE="$temp/app"
export PRIVACYPIPE_INTEGRATION_PASSWORD_FILE="$temp/app"
export PRIVACYPIPE_DB_PORT=0 PRIVACYPIPE_RECOVERY_FIXTURE_DIRECTORY="$temp"
export PRIVACYPIPE_BACKUP_KEY_FILE="$temp/backup.key"
unset PRIVACYPIPE_BACKUP_DAYS
cleanup() {
  local status=$?
  trap - EXIT
  if ! "${target_compose[@]}" down --volumes --remove-orphans; then status=1; fi
  if ! "${source_compose[@]}" down --volumes --remove-orphans; then status=1; fi
  # Only this invocation's generated directory, archives, and keys.
  for file in "$temp/admin" "$temp/app" "$temp/backup.key" "$temp/wrong.key" "$temp/manifest.key" "$temp/database.ppb" "$temp/manifest.ppb" "$temp/wrong-output" "$temp/fields/key-v1.bin"; do
    [[ ! -f "$file" ]] || unlink "$file"
  done
  [[ ! -d "$temp/fields" ]] || rmdir "$temp/fields"
  rmdir "$temp"
  exit "$status"
}
trap cleanup EXIT
trap 'exit 130' INT
trap 'exit 143' TERM
openssl rand -hex 32 > "$temp/admin"
openssl rand -hex 32 > "$temp/app"
chmod 0444 "$temp/admin" "$temp/app"
mkdir -m 0700 "$temp/fields"
for file in "$temp/backup.key" "$temp/wrong.key" "$temp/manifest.key" "$temp/fields/key-v1.bin"; do openssl rand 32 > "$file"; done
test_project=tests/PrivacyPipe.Infrastructure.Tests/PrivacyPipe.Infrastructure.Tests.csproj
worker=src/PrivacyPipe.Recovery/bin/Release/net10.0/PrivacyPipe.Recovery.dll
[[ -f "$worker" ]] || { echo 'Build Release first.' >&2; exit 1; }
select_port() {
  local address
  address="$("$@" port db 5432)"
  [[ "$address" == 127.0.0.1:* ]] || { echo 'Unexpected non-loopback binding.' >&2; exit 1; }
  export PRIVACYPIPE_INTEGRATION_PORT="${address##*:}"
}
"${source_compose[@]}" up -d --wait --wait-timeout 60 --pull never
select_port "${source_compose[@]}"
dotnet test "$test_project" -c Release --no-restore --no-build --filter 'TestCategory=Integration&TestCategory=MigrationSetup'
dotnet test "$test_project" -c Release --no-restore --no-build --filter 'TestCategory=RecoveryIntegration&FullyQualifiedName~SeedRecoverySource'
# Trusted, fresh, disposable source. Custom PostgreSQL archive streams directly to authenticated encryption.
"${source_compose[@]}" exec -T db pg_dump -U postgres -d privacypipe_test --schema=privacypipe --format=custom --no-acl |
  dotnet "$worker" seal-database > "$temp/database.ppb"
[[ -s "$temp/database.ppb" ]]
if PRIVACYPIPE_BACKUP_KEY_FILE="$temp/wrong.key" dotnet "$worker" open-database < "$temp/database.ppb" > "$temp/wrong-output"; then
  echo 'Wrong backup key was accepted.' >&2; exit 1
fi
[[ ! -s "$temp/wrong-output" ]] || { echo 'Unauthenticated plaintext emitted.' >&2; exit 1; }
dotnet test "$test_project" -c Release --no-restore --no-build --filter 'TestCategory=RecoveryIntegration&FullyQualifiedName~PurgeSourceAndSealIndependentManifest'
"${target_compose[@]}" up -d --wait --wait-timeout 60 --pull never
select_port "${target_compose[@]}"
# Verify distinct, explicitly test-only destination. It has no application/worker connections.
source_id="$("${source_compose[@]}" ps -q db)"
target_id="$("${target_compose[@]}" ps -q db)"
[[ -n "$target_id" && "$target_id" != "$source_id" ]]
[[ "$(docker inspect -f '{{index .Config.Labels "com.docker.compose.project"}}' "$target_id")" == "$project-dst" ]]
[[ "$("${target_compose[@]}" exec -T db psql -U postgres -d privacypipe_test -Atc 'select current_database()')" == privacypipe_test ]]
# --clean applies ONLY to the freshly created disposable target schema, never the user's database.
dotnet "$worker" open-database < "$temp/database.ppb" |
  "${target_compose[@]}" exec -T db pg_restore -U postgres -d privacypipe_test --clean --if-exists --single-transaction --exit-on-error --no-acl
dotnet test "$test_project" -c Release --no-restore --no-build --filter 'TestCategory=RecoveryIntegration&FullyQualifiedName~RestoreReconcilesPurge'
echo "Recovery fixture archive bytes: $(wc -c < "$temp/database.ppb")"
echo 'Disposable PostgreSQL resource snapshots (CPU / memory):'
docker stats --no-stream --format '{{.CPUPerc}} / {{.MemUsage}}' "$source_id" "$target_id"
