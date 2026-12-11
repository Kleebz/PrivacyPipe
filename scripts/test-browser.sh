#!/usr/bin/env bash
set -euo pipefail
root="$(cd "$(dirname "${BASH_SOURCE[0]}")/.." && pwd)"
cd "$root"
if [[ -x "$root/.dotnet/dotnet" ]]; then export PATH="$root/.dotnet:$PATH"; fi
export DOTNET_CLI_TELEMETRY_OPTOUT=1 DOTNET_GENERATE_ASPNET_CERTIFICATE=false
export PLAYWRIGHT_BROWSERS_PATH="$root/artifacts/browser-runtime"
[[ -d "$PLAYWRIGHT_BROWSERS_PATH" ]] || { echo 'Install the pinned fixture browser runtime as documented first.' >&2; exit 1; }
# No external interface or default route: actual headless tests run without network access.
scripts/with-offline-network.sh bash -c '
  set -e
  dotnet test tests/PrivacyPipe.BrowserWorker.Tests/PrivacyPipe.BrowserWorker.Tests.csproj -c Release --no-build --no-restore --filter "TestCategory=BrowserIntegration"
  worker=src/PrivacyPipe.BrowserWorker/bin/Release/net10.0/PrivacyPipe.BrowserWorker.dll
  expiry=$(date -u -d "+2 minutes" +%Y-%m-%dT%H:%M:%SZ)
  result=$(printf "{\"Id\":\"%s\",\"Scenario\":1,\"SessionReference\":\"%s\",\"ExpiresAt\":\"%s\"}" "$(uuidgen)" "$(uuidgen)" "$expiry" | dotnet "$worker" --fixture-preview)
  [[ "$result" == 1 ]] || { echo "Isolated browser process preview failed." >&2; exit 1; }
  echo "Isolated browser process preview passed."
'
