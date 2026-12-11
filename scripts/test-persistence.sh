#!/usr/bin/env bash
set -euo pipefail

root="$(cd "$(dirname "${BASH_SOURCE[0]}")/.." && pwd)"
cd "$root"
if [[ -x "$root/.dotnet/dotnet" ]]; then
  export PATH="$root/.dotnet:$PATH"
fi
export DOTNET_CLI_TELEMETRY_OPTOUT=1 DOTNET_GENERATE_ASPNET_CERTIFICATE=false

# Never target a remote Docker daemon or reuse the development Compose project.
if [[ -n "${DOCKER_CONTEXT:-}" ]]; then
  docker_endpoint="$(docker context inspect "$DOCKER_CONTEXT" --format '{{.Endpoints.docker.Host}}')"
else
  docker_endpoint="${DOCKER_HOST:-$(docker context inspect --format '{{.Endpoints.docker.Host}}')}"
fi
if [[ "$docker_endpoint" != unix://* ]]; then
  echo "The persistence test harness requires a local Docker Unix socket." >&2
  exit 1
fi

test_project=tests/PrivacyPipe.Infrastructure.Tests/PrivacyPipe.Infrastructure.Tests.csproj
api_test_project=tests/PrivacyPipe.Api.Tests/PrivacyPipe.Api.Tests.csproj
if [[ ! -f tests/PrivacyPipe.Infrastructure.Tests/bin/Release/net10.0/PrivacyPipe.Infrastructure.Tests.dll ||
      ! -f tests/PrivacyPipe.Api.Tests/bin/Release/net10.0/PrivacyPipe.Api.Tests.dll ]]; then
  echo "Build PrivacyPipe.slnx in Release configuration before running integration tests." >&2
  exit 1
fi

umask 077
secret_dir="$(mktemp -d)"
project="privacy-pipe-test-$(openssl rand -hex 8)"
compose=(docker compose --env-file /dev/null --project-name "$project"
  -f "$root/deploy/compose.yaml" -f "$root/deploy/compose.test.yaml")
export PRIVACYPIPE_DB_ADMIN_PASSWORD_FILE="$secret_dir/admin"
export PRIVACYPIPE_DB_APP_PASSWORD_FILE="$secret_dir/app"
export PRIVACYPIPE_DB_PORT=0
export PRIVACYPIPE_INTEGRATION_PASSWORD_FILE="$PRIVACYPIPE_DB_APP_PASSWORD_FILE"

cleanup() {
  local status=$?
  trap - EXIT
  # The project name and private volume belong exclusively to this invocation.
  if ! "${compose[@]}" down --volumes --remove-orphans; then
    echo "Failed to remove disposable Compose project $project." >&2
    status=1
  fi
  for file in "$secret_dir/admin" "$secret_dir/app"; do
    if [[ -f "$file" ]]; then
      unlink "$file"
    fi
  done
  rmdir "$secret_dir"
  exit "$status"
}
trap cleanup EXIT
trap 'exit 130' INT
trap 'exit 143' TERM
openssl rand -hex 32 > "$PRIVACYPIPE_DB_ADMIN_PASSWORD_FILE"
openssl rand -hex 32 > "$PRIVACYPIPE_DB_APP_PASSWORD_FILE"
# Docker file secrets are bind mounts. The container's non-root PostgreSQL
# user needs read access; the mode-0700 host directory protects the files.
chmod 0444 "$PRIVACYPIPE_DB_ADMIN_PASSWORD_FILE" "$PRIVACYPIPE_DB_APP_PASSWORD_FILE"

"${compose[@]}" config --quiet
"${compose[@]}" up -d --wait --wait-timeout 60 --pull never
address="$("${compose[@]}" port db 5432)"
if [[ "$address" != 127.0.0.1:* ]]; then
  echo "Unexpected test database binding: expected loopback." >&2
  exit 1
fi
export PRIVACYPIPE_INTEGRATION_PORT="${address##*:}"

dotnet test "$test_project" -c Release --no-restore --no-build \
  --filter 'TestCategory=Integration&TestCategory=MigrationSetup'
dotnet test "$test_project" -c Release --no-restore --no-build \
  --filter 'TestCategory=Integration&TestCategory!=AfterRestart&TestCategory!=MigrationSetup&TestCategory!=TemporalIntegration&TestCategory!=RecoveryIntegration'

dotnet test "$api_test_project" -c Release --no-restore --no-build \
  --filter 'TestCategory=Integration'

# Restart the isolated server with its existing volume. No runtime project used.
"${compose[@]}" stop db
"${compose[@]}" up -d --wait --wait-timeout 60 --pull never
address="$("${compose[@]}" port db 5432)"
if [[ "$address" != 127.0.0.1:* ]]; then
  echo "Unexpected test database binding after restart." >&2
  exit 1
fi
export PRIVACYPIPE_INTEGRATION_PORT="${address##*:}"
dotnet test "$test_project" -c Release --no-restore --no-build \
  --filter 'TestCategory=Integration&TestCategory=AfterRestart&TestCategory!=TemporalIntegration'
