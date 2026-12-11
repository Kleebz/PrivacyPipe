#!/bin/sh
set -eu
case "$PRIVACYPIPE_TEMPORAL_NAMESPACE" in privacypipe-local|privacypipe-test) ;; *) echo 'Invalid namespace.' >&2; exit 1;; esac
# Prefer describe before create, including after restarting existing volumes.
for attempt in $(seq 1 20); do
    if temporal operator namespace describe --namespace "$PRIVACYPIPE_TEMPORAL_NAMESPACE" >/dev/null 2>&1; then
        exit 0
    fi
    if temporal operator namespace create --namespace "$PRIVACYPIPE_TEMPORAL_NAMESPACE" --retention 30d >/dev/null 2>&1; then
        exit 0
    fi
    sleep 2
done
echo 'Temporal namespace unavailable.' >&2
exit 1
