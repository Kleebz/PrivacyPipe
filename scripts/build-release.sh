#!/usr/bin/env bash
set -euo pipefail
root="$(cd "$(dirname "${BASH_SOURCE[0]}")/.." && pwd)"
cd "$root"
if [[ -x "$root/.dotnet/dotnet" ]]; then export PATH="$root/.dotnet:$PATH"; fi
export DOTNET_CLI_TELEMETRY_OPTOUT=1 DOTNET_GENERATE_ASPNET_CERTIFICATE=false
version=0.1.0-fixture.1
[[ "$(dotnet --version)" == 10.0.405 ]] || { echo 'Pinned .NET SDK required.' >&2; exit 1; }
[[ "$(node --version)" == v26.14.0 && "$(npm --version)" == 11.21.3 ]] || { echo 'Pinned Node and npm required.' >&2; exit 1; }
[[ "${DOCKER_HOST:-$(docker context inspect --format '{{.Endpoints.docker.Host}}')}" == unix://* && -z "${DOCKER_CONTEXT:-}" ]] || { echo 'Local Docker required.' >&2; exit 1; }
# Never build a release with local dashboard env files or Vite environment overrides.
if find web -maxdepth 1 -type f -name '.env*' ! -name '.env.example' -print -quit | grep -q . ||
    compgen -e | grep -q '^VITE_'; then
  echo 'Remove local dashboard build environment overrides before release.' >&2; exit 1
fi
umask 077
stage="$(mktemp -d)"
trap 'rm -rf -- "$stage"' EXIT
npm ci --prefix web --ignore-scripts --no-audit --no-fund
scripts/build-dashboard.sh
# Separate build/restore caches prevent unrelated local builds from altering release manifests.
build="$stage/build"
publish="$stage/publish"
mkdir "$publish"
dotnet restore PrivacyPipe.slnx --locked-mode --artifacts-path "$build" -p:Version="$version" -p:UseAppHost=false
for pair in Api:api Worker:worker Cli:cli Mcp:mcp Recovery:recovery BrowserWorker:browser; do
  project="${pair%:*}"; target="${pair#*:}"
  dotnet publish "src/PrivacyPipe.$project/PrivacyPipe.$project.csproj" -c Release --no-restore --no-self-contained --artifacts-path "$build" -o "$publish/$target" \
    -p:Version="$version" -p:PathMap="$stage=/_/release-build" -p:DebugType=None -p:DebugSymbols=false -p:ContinuousIntegrationBuild=true -p:UseAppHost=false
  install -m 0644 LICENSE NOTICE "$publish/$target/"
done
find "$publish" -type d -exec chmod 0755 {} +
find "$publish" -type f -exec chmod a+rX {} +
# No repo context, local config, keys, databases or symbols sent to the daemon.
find "$publish" -type f \( -name '*.key' -o -name '*.token' -o -name '*.pem' -o -name '*.pdb' -o -name '*.db' -o -name '*.sqlite*' -o -name '*.dump' -o -name '*.ppb' -o -name '*.ppx' -o -name '*.pfx' -o -name 'appsettings*.json' -o -name 'secrets.json' -o -name '.env*' \) -print -quit | grep -q . && { echo 'Prohibited build output.' >&2; exit 1; }
mkdir -p "$root/artifacts/release"
(cd "$publish"; find . -type f -print0 | sort -z | xargs -0 sha256sum) > "$root/artifacts/release/$version.files.sha256"
find "$publish" -exec touch -h -d @0 {} +
# Separate contexts per worker: browser runtime contains no API, DB or agent code.
mkdir "$stage/core-context" "$stage/browser-context"
mv "$publish"/{api,worker,cli,mcp,recovery} "$stage/core-context/"
mv "$publish/browser" "$stage/browser-context/"
docker build --network none --build-arg VERSION="$version" --build-arg SOURCE_DATE_EPOCH=0 -f "$root/deploy/release/core.Dockerfile" -t "privacy-pipe-core:$version" "$stage/core-context"
docker build --network none --build-arg VERSION="$version" --build-arg SOURCE_DATE_EPOCH=0 -f "$root/deploy/release/browser.Dockerfile" -t "privacy-pipe-browser:$version" "$stage/browser-context"
docker image inspect "privacy-pipe-core:$version" "privacy-pipe-browser:$version" --format '{{.Id}} {{index .Config.Labels "org.opencontainers.image.version"}}' > "$root/artifacts/release/$version.images.txt"
