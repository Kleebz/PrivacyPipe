#!/usr/bin/env bash
# The same local gates are used by the hosted workflow. No credentials or live endpoints.
set -euo pipefail
root="$(cd "$(dirname "${BASH_SOURCE[0]}")/.." && pwd)"
cd "$root"
if [[ -x "$root/.dotnet/dotnet" ]]; then export PATH="$root/.dotnet:$PATH"; fi
export DOTNET_CLI_TELEMETRY_OPTOUT=1 DOTNET_GENERATE_ASPNET_CERTIFICATE=false
[[ $# == 1 && "$1" =~ ^(build|integration|release)$ ]] || { echo 'Usage: scripts/check-ci.sh build|integration|release' >&2; exit 2; }
[[ "$(dotnet --version)" == 10.0.405 && "$(node --version)" == v26.14.0 && "$(npm --version)" == 11.21.3 ]] ||
  { echo 'Use the pinned .NET, Node and npm versions.' >&2; exit 1; }
case "$1" in
  build)
    python3 scripts/check-public-source.py --self-test
    python3 scripts/check-public-source.py
    git diff --check
    dotnet restore PrivacyPipe.slnx --locked-mode
    npm ci --prefix web --ignore-scripts --no-audit --no-fund
    scripts/build-dashboard.sh
    dotnet build PrivacyPipe.slnx -c Release --no-restore -m:2 -nodeReuse:false
    # A missing network namespace capability is a failed gate, not an online fallback.
    scripts/with-offline-network.sh dotnet test PrivacyPipe.slnx -c Release --no-build --no-restore --filter "TestCategory!=Integration" -m:2
    dotnet format PrivacyPipe.slnx --verify-no-changes --no-restore
    audit="$(mktemp)"
    trap 'unlink "$audit"' EXIT
    dotnet list PrivacyPipe.slnx package --vulnerable --include-transitive --format json --no-restore > "$audit"
    python3 - "$audit" <<'PY'
import json,sys
from pathlib import Path
report=json.loads(Path(sys.argv[1]).read_text())
if not report.get("projects"):
    raise SystemExit("NuGet audit did not return projects.")
def findings(obj):
    if isinstance(obj,dict):
        if obj.get("vulnerabilities"): yield 1
        for v in obj.values(): yield from findings(v)
    elif isinstance(obj,list):
        for v in obj: yield from findings(v)
if any(findings(report)):
    raise SystemExit("NuGet audit reported vulnerabilities; review before proceeding.")
print("NuGet audit: no reported vulnerable packages.")
PY
    npm audit --prefix web --audit-level=low
    ;;
  integration)
    scripts/test-persistence.sh
    scripts/test-temporal.sh
    scripts/test-workflow-time.sh
    scripts/test-browser.sh
    scripts/test-recovery.sh
    scripts/test-dashboard.sh
    ;;
  release)
    # Local builds only: compare files and layers, then exercise the package.
    version=0.1.0-fixture.1
    check="$(mktemp -d)"
    trap 'for file in "$check/"*; do [[ ! -f "$file" ]] || unlink "$file"; done; rmdir "$check"' EXIT
    scripts/build-release.sh
    cp "artifacts/release/$version.files.sha256" "$check/files"
    docker image inspect "privacy-pipe-core:$version" "privacy-pipe-browser:$version" --format '{{json .RootFS.Layers}}' > "$check/layers"
    scripts/build-release.sh
    cmp "$check/files" "artifacts/release/$version.files.sha256"
    docker image inspect "privacy-pipe-core:$version" "privacy-pipe-browser:$version" --format '{{json .RootFS.Layers}}' > "$check/new-layers"
    cmp "$check/layers" "$check/new-layers"
    echo 'Release file hashes and root filesystem layers are reproducible.'
    scripts/test-release.sh
    scripts/test-temporal.sh --release-image
    ;;
esac
