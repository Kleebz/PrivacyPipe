#!/usr/bin/env bash
set -euo pipefail
root="$(cd "$(dirname "${BASH_SOURCE[0]}")/.." && pwd)"
cd "$root"
npm --prefix web run check
npm --prefix web run build
# Only generated static files; copied into the API's ignored webroot.
target="$root/src/PrivacyPipe.Api/wwwroot/dashboard"
mkdir -p "$target/assets"
find "$target/assets" -maxdepth 1 -type f \( -name "index-*.js" -o -name "index-*.css" \) -delete
cp web/dist/index.html "$target/index.html"
cp web/dist/assets/index-*.js web/dist/assets/index-*.css "$target/assets/"
