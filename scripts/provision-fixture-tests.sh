#!/usr/bin/env bash
# Obtain pinned public fixture dependencies only. No real provider or application data.
set -euo pipefail
root="$(cd "$(dirname "${BASH_SOURCE[0]}")/.." && pwd)"
cd "$root"
[[ "${DOCKER_HOST:-$(docker context inspect --format '{{.Endpoints.docker.Host}}')}" == unix://* && -z "${DOCKER_CONTEXT:-}" ]] ||
  { echo 'Local Docker socket required.' >&2; exit 1; }
# Extract only the pinned image references from the two reviewed local Compose files.
while IFS= read -r image; do
  [[ "$image" =~ ^(postgres:|temporalio/(admin-tools|server):)[A-Za-z0-9._-]+@sha256:[a-f0-9]{64}$ ]] ||
    { echo 'Unexpected or unpinned fixture image.' >&2; exit 1; }
  docker pull "$image"
done < <(awk '$1=="image:" {print $2}' deploy/compose.yaml deploy/compose.temporal.yaml | sort -u)
scripts/fetch-temporal-test-server.sh
export PLAYWRIGHT_BROWSERS_PATH="$root/artifacts/browser-runtime"
[[ -x web/node_modules/.bin/playwright ]] || { echo 'First run scripts/check-ci.sh build.' >&2; exit 1; }
web/node_modules/.bin/playwright install chromium --only-shell
