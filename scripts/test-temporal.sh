#!/usr/bin/env bash
set -euo pipefail
root="$(cd "$(dirname "${BASH_SOURCE[0]}")/.." && pwd)"
cd "$root"
if [[ -x "$root/.dotnet/dotnet" ]]; then export PATH="$root/.dotnet:$PATH"; fi
export DOTNET_CLI_TELEMETRY_OPTOUT=1 DOTNET_GENERATE_ASPNET_CERTIFICATE=false
if [[ -n "${DOCKER_CONTEXT:-}" ]]; then
    endpoint="$(docker context inspect "$DOCKER_CONTEXT" --format '{{.Endpoints.docker.Host}}')"
else
    endpoint="${DOCKER_HOST:-$(docker context inspect --format '{{.Endpoints.docker.Host}}')}"
fi
[[ "$endpoint" == unix://* ]] || { echo 'Require local Docker Unix socket.' >&2; exit 1; }
if [[ $# -gt 1 || ($# -eq 1 && "$1" != --release-image) ]]; then echo 'Unknown test option.' >&2; exit 2; fi
release_image=false
if [[ ${1:-} == --release-image ]]; then
    release_image=true
    docker image inspect privacy-pipe-core:0.1.0-fixture.1 >/dev/null
fi
test_project=tests/PrivacyPipe.Workflows.Tests/PrivacyPipe.Workflows.Tests.csproj
app_tests=tests/PrivacyPipe.Infrastructure.Tests/PrivacyPipe.Infrastructure.Tests.csproj
worker=src/PrivacyPipe.Worker/bin/Release/net10.0/PrivacyPipe.Worker.dll
[[ -f "$worker" && -f tests/PrivacyPipe.Workflows.Tests/bin/Release/net10.0/PrivacyPipe.Workflows.Tests.dll ]] ||
    { echo 'Build Release before running Temporal tests.' >&2; exit 1; }
umask 077
temp="$(mktemp -d)"
project="privacy-pipe-temporal-test-$(openssl rand -hex 8)"
compose=(docker compose --env-file /dev/null --project-name "$project" -f "$root/deploy/compose.temporal.yaml")
app_compose=(docker compose --env-file /dev/null --project-name "$project-app" -f "$root/deploy/compose.yaml" -f "$root/deploy/compose.test.yaml")
export PRIVACYPIPE_DB_ADMIN_PASSWORD_FILE="$temp/app-credentials/admin"
export PRIVACYPIPE_DB_APP_PASSWORD_FILE="$temp/app-credentials/app"
export PRIVACYPIPE_INTEGRATION_PASSWORD_FILE="$PRIVACYPIPE_DB_APP_PASSWORD_FILE" PRIVACYPIPE_DB_PORT=0
export PRIVACYPIPE_TEMPORAL_SECRET_DIR="$temp/credentials"
export PRIVACYPIPE_TEMPORAL_NAMESPACE=privacypipe-test PRIVACYPIPE_TEMPORAL_PORT=0 PRIVACYPIPE_TEMPORAL_TEST=1
cleanup() {
    local status=$?
    trap - EXIT
    if ! "${compose[@]}" down --volumes --remove-orphans; then status=1; fi
    if ! "${app_compose[@]}" down --volumes --remove-orphans; then status=1; fi
    if [[ -d "$temp/app-credentials" ]]; then
        for f in "$temp/app-credentials/"*; do [[ ! -f "$f" ]] || unlink "$f"; done
        rmdir "$temp/app-credentials"
    fi
    # Delete only the private temporary directory created by this invocation.
    if [[ -d "$temp/credentials" ]]; then
        for f in "$temp/credentials/"*; do [[ ! -f "$f" ]] || unlink "$f"; done
        rmdir "$temp/credentials"
    fi
    if [[ -d "$temp/client-only" ]]; then
        for f in "$temp/client-only/"*; do [[ ! -f "$f" ]] || unlink "$f"; done
        rmdir "$temp/client-only"
    fi
    rmdir "$temp"
    exit "$status"
}
trap cleanup EXIT
trap 'exit 130' INT
trap 'exit 143' TERM
scripts/create-temporal-secrets.sh "$PRIVACYPIPE_TEMPORAL_SECRET_DIR"
mkdir -m 0700 "$temp/app-credentials"
openssl rand -hex 32 > "$PRIVACYPIPE_DB_ADMIN_PASSWORD_FILE"
openssl rand -hex 32 > "$PRIVACYPIPE_DB_APP_PASSWORD_FILE"
chmod 0444 "$PRIVACYPIPE_DB_ADMIN_PASSWORD_FILE" "$PRIVACYPIPE_DB_APP_PASSWORD_FILE"
"${app_compose[@]}" config --quiet
"${app_compose[@]}" up -d --wait --wait-timeout 60 --pull never
set_app_port() {
    local address
    address="$("${app_compose[@]}" port db 5432)"
    [[ "$address" == 127.0.0.1:* ]] || { echo 'Expected isolated app loopback binding.' >&2; exit 1; }
    export PRIVACYPIPE_INTEGRATION_PORT="${address##*:}"
}
set_app_port
dotnet test "$app_tests" -c Release --no-build --no-restore --filter 'TestCategory=Integration&TestCategory=MigrationSetup'

"${compose[@]}" config --quiet
"${compose[@]}" up -d --wait --wait-timeout 120 --pull never temporal
"${compose[@]}" run --rm --no-deps --pull never temporal-namespace
# Assert that the dedicated schema owner cannot administer roles or databases.
role_check="$("${compose[@]}" exec -T temporal-db psql -U postgres -d postgres -Atc "
SELECT NOT rolsuper AND NOT rolcreatedb AND NOT rolcreaterole AND NOT rolreplication
    AND (SELECT count(*) FROM pg_database WHERE datname IN ('temporal', 'temporal_visibility') AND datdba = pg_roles.oid) = 2
    AND NOT EXISTS (SELECT FROM pg_database WHERE datname LIKE 'privacypipe%')
FROM pg_roles WHERE rolname = 'temporal_runtime';")"
[[ "$role_check" == t ]] || { echo 'Temporal persistence isolation check failed.' >&2; exit 1; }
set_port() {
    local address
    address="$("${compose[@]}" port temporal 7233)"
    [[ "$address" == 127.0.0.1:* ]] || { echo 'Expected loopback binding.' >&2; exit 1; }
    export PRIVACYPIPE_TEMPORAL_PORT="${address##*:}"
}
set_port
dotnet "$worker" --check
dotnet "$worker" --status
if [[ "$release_image" == true ]]; then
    mkdir -m 0700 "$temp/client-only"
    cp "$PRIVACYPIPE_TEMPORAL_SECRET_DIR"/{ca.pem,client.pem,client.key} "$temp/client-only/"
    docker run --rm --network host --user "$(id -u):$(id -g)" --read-only --cap-drop ALL \
        --security-opt no-new-privileges -v "$temp/client-only:/client:ro" \
        -e PRIVACYPIPE_TEMPORAL_SECRET_DIR=/client -e PRIVACYPIPE_TEMPORAL_PORT -e PRIVACYPIPE_TEMPORAL_NAMESPACE \
        --entrypoint dotnet privacy-pipe-core:0.1.0-fixture.1 /app/worker/PrivacyPipe.Worker.dll --check
fi
dotnet test "$test_project" -c Release --no-build --no-restore --filter 'TestCategory=Integration&TestCategory!=AfterRestart&TestCategory!=VirtualTime'
dotnet test "$app_tests" -c Release --no-build --no-restore --filter 'TestCategory=TemporalIntegration&TestCategory!=AfterRestart'
dotnet "$worker" --status
# Both server and DB stop; the disposable database volume is kept.
"${compose[@]}" stop temporal temporal-db
"${app_compose[@]}" stop db
"${app_compose[@]}" up -d --wait --wait-timeout 60 --pull never db
set_app_port
# Start existing containers without changing published port or schema.
"${compose[@]}" start temporal-db
"${compose[@]}" start temporal
set_port
# Startup can take several seconds. Poll the actual authenticated health check, bounded.
healthy=false
for _ in $(seq 1 20); do
    if dotnet "$worker" --check >/dev/null 2>&1; then healthy=true; break; fi
    sleep 1
done
[[ "$healthy" == true ]] || { echo 'Temporal did not recover after restart.' >&2; exit 1; }
dotnet test "$test_project" -c Release --no-build --no-restore --filter 'TestCategory=Integration&TestCategory=AfterRestart&TestCategory!=VirtualTime'
dotnet test "$app_tests" -c Release --no-build --no-restore --filter 'TestCategory=TemporalIntegration&TestCategory=AfterRestart'
