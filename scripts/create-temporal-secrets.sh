#!/usr/bin/env bash
set -euo pipefail
root="$(cd "$(dirname "${BASH_SOURCE[0]}")/.." && pwd -P)"
if [[ $# != 1 ]]; then echo 'Usage: create-temporal-secrets.sh NEW_EXTERNAL_DIRECTORY' >&2; exit 2; fi
parent="$(realpath -e "$(dirname "$1")")"
dir="$parent/$(basename "$1")"
if [[ "$dir" == "$root" || "$dir" == "$root/"* || -e "$dir" || -L "$dir" ]]; then
    echo 'Require a new directory outside repository.' >&2; exit 2
fi
umask 077
mkdir -m 0700 "$dir"
openssl rand -hex 32 > "$dir/db-admin"
openssl rand -hex 32 > "$dir/db-role"
openssl req -x509 -newkey rsa:3072 -nodes -sha256 -days 365 -subj '/CN=PrivacyPipe local Temporal CA' \
    -addext 'basicConstraints=critical,CA:TRUE,pathlen:0' -addext 'keyUsage=critical,keyCertSign,cRLSign' \
    -keyout "$dir/ca.key" -out "$dir/ca.pem" 2>/dev/null
for role in server client; do
    openssl req -new -newkey rsa:2048 -nodes -subj "/CN=PrivacyPipe local Temporal $role" \
        -keyout "$dir/$role.key" -out "$dir/$role.csr" 2>/dev/null
    if [[ "$role" == server ]]; then
        printf '%s\n' 'basicConstraints=critical,CA:FALSE' 'keyUsage=critical,digitalSignature,keyEncipherment' \
            'extendedKeyUsage=serverAuth,clientAuth' 'subjectAltName=DNS:temporal,DNS:localhost,IP:127.0.0.1' > "$dir/$role.ext"
    else
        printf '%s\n' 'basicConstraints=critical,CA:FALSE' 'keyUsage=critical,digitalSignature,keyEncipherment' \
            'extendedKeyUsage=clientAuth' > "$dir/$role.ext"
    fi
    openssl x509 -req -in "$dir/$role.csr" -CA "$dir/ca.pem" -CAkey "$dir/ca.key" -CAcreateserial \
        -days 90 -sha256 -extfile "$dir/$role.ext" -out "$dir/$role.pem" 2>/dev/null
    unlink "$dir/$role.csr"
    unlink "$dir/$role.ext"
done
unlink "$dir/ca.srl"
# Bind-mounted file secrets are read by distinct non-root container users; parent stays private.
chmod 0444 "$dir/db-admin" "$dir/db-role" "$dir/ca.pem" "$dir/server.pem" "$dir/server.key" "$dir/client.pem" "$dir/client.key"
echo 'Local Temporal credentials generated outside repository; no secrets printed.'
