#!/usr/bin/env bash
# Execute a fixture command in a fresh network namespace with loopback only.
# Never run a test online or weaken the host's security policy.
set -euo pipefail
[[ $# -gt 0 ]] || { echo 'A fixture command is required.' >&2; exit 2; }
if [[ "${PRIVACYPIPE_HOSTED_NETWORK_NAMESPACE:-}" == 1 ]]; then
  # Ubuntu 24.04 restricts unprivileged user namespaces. On an ephemeral hosted
  # runner only, the privileged setup creates the isolated network, then
  # irreversibly drops UID/GID, supplementary groups and capabilities BEFORE tests.
  [[ "${GITHUB_ACTIONS:-}" == true && "${RUNNER_ENVIRONMENT:-}" == github-hosted && "$(id -u)" != 0 ]] ||
    { echo 'Hosted namespace setup requires a non-root ephemeral GitHub runner.' >&2; exit 1; }
  sudo -n /usr/bin/unshare --net -- /bin/bash -c '
    set -e
    /usr/sbin/ip link set lo up
    uid=$1; gid=$2; path=$3; home=$4; dotnet_root=$5; browser_path=$6
    shift 6
    exec /usr/bin/setpriv --reuid "$uid" --regid "$gid" --clear-groups --bounding-set=-all --inh-caps=-all --ambient-caps=-all --no-new-privs \
      /usr/bin/env -i PATH="$path" HOME="$home" DOTNET_ROOT="$dotnet_root" PLAYWRIGHT_BROWSERS_PATH="$browser_path" \
      DOTNET_CLI_TELEMETRY_OPTOUT=1 DOTNET_GENERATE_ASPNET_CERTIFICATE=false "$@"
  ' offline "$(id -u)" "$(id -g)" "$PATH" "$HOME" "${DOTNET_ROOT:-}" "${PLAYWRIGHT_BROWSERS_PATH:-}" "$@"
else
  unshare --user --map-root-user --net bash -c 'set -e; ip link set lo up; exec "$@"' offline "$@"
fi
