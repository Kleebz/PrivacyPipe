#!/usr/bin/env bash
set -euo pipefail
root="$(cd "$(dirname "${BASH_SOURCE[0]}")/.." && pwd)"
cd "$root"
[[ "$(uname -s)" == Linux && "$(uname -m)" == x86_64 ]] || { echo 'Pinned test server installer supports Linux x86-64 only.' >&2; exit 1; }
version=1.42.0
artifact="temporal-test-server_${version}_linux_amd64"
dest="$root/artifacts/temporal-test-server/$version"
mkdir -p "$dest"
archive="$(mktemp)"
trap 'unlink "$archive"' EXIT
curl --fail --silent --show-error --location --max-time 180 \
    "https://temporal.download/assets/temporalio/sdk-java/releases/download/v$version/$artifact.tar.gz" -o "$archive"
printf '%s  %s\n' 'ccef8814fe9207483ffd21db3588455f85f5cbf47b53c43e66e87d7afd0fd334' "$archive" | sha256sum --check --status
tar -xzf "$archive" -C "$dest" --strip-components=1 "$artifact/temporal-test-server"
chmod 0700 "$dest/temporal-test-server"
printf 'Verified cached time-skipping test server in ignored artifacts directory.\n'
