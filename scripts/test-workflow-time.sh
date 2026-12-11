#!/usr/bin/env bash
set -euo pipefail
root="$(cd "$(dirname "${BASH_SOURCE[0]}")/.." && pwd)"
cd "$root"
if [[ -x "$root/.dotnet/dotnet" ]]; then export PATH="$root/.dotnet:$PATH"; fi
export DOTNET_CLI_TELEMETRY_OPTOUT=1 DOTNET_GENERATE_ASPNET_CERTIFICATE=false
export PRIVACYPIPE_TEMPORAL_TEST_SERVER_PATH="$root/artifacts/temporal-test-server/1.42.0/temporal-test-server"
printf '%s  %s\n' '01f6c209c07b22a06ff6df4a47d6c4e61f5846463ffb36884e18f39f29a7c832' "$PRIVACYPIPE_TEMPORAL_TEST_SERVER_PATH" | sha256sum --check --status ||
    { echo 'Run scripts/fetch-temporal-test-server.sh to provision the pinned Linux test binary.' >&2; exit 1; }
dotnet test tests/PrivacyPipe.Workflows.Tests/PrivacyPipe.Workflows.Tests.csproj -c Release --no-build --no-restore --filter 'TestCategory=VirtualTime'
