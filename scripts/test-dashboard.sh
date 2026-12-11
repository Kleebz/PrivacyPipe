#!/usr/bin/env bash
set -euo pipefail
root="$(cd "$(dirname "${BASH_SOURCE[0]}")/.." && pwd)"
cd "$root"
export PLAYWRIGHT_BROWSERS_PATH="$root/artifacts/browser-runtime"
[[ -d "$PLAYWRIGHT_BROWSERS_PATH" && -f web/dist/index.html ]] || { echo 'Build the dashboard and install pinned browser fixture runtime first.' >&2; exit 1; }
scripts/with-offline-network.sh npm --prefix web test
