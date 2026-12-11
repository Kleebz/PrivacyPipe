# 030 — Recovery verification

- Locked restore and Release build passed, zero warnings/errors. One concurrent build attempt reported prematurely exited MSBuild nodes; the bounded two-node rebuild passed. Formatting completed.
- `dotnet test PrivacyPipe.slnx -c Release --no-build --no-restore --filter 'TestCategory!=Integration' -m:2`: 91 passed, including authenticated backup wrong key/purpose, tampering, retention expiry and manifest separation.
- `scripts/test-persistence.sh`: 32 passed (1 migration, 26 infrastructure, 2 API, 3 after actual DB restart). Ops route real loopback scope verified; service role denied, DB reachable, outbound false and unobserved workers explicitly shown.
- `scripts/test-recovery.sh`: 3 distinct recovery phase tests plus repeated migration setup passed. Actual encrypted pg_dump custom archive streamed and restored using pg_restore in a second fresh disposable PostgreSQL instance. Wrong backup key emitted zero bytes, wrong field key failed protected read; pre-purge record existed only while target was quarantined; reconciliation denied while not paused, erased restored deleted profile on authenticated manifest, idempotent repeat, canceled old attempt, unaffected other profile and enforced pause. No real records or backups.
- `scripts/test-temporal.sh`: final 7 passed plus repeated migration setup. Initial queue observation before registered queues returned NotFound, corrected to explicit unknown (null), after actual fixture pollers observed counts standard 1/synthetic 3. Actual Temporal + app PostgreSQL + worker restart passed.
- `scripts/test-workflow-time.sh`: 3 passed, `scripts/test-browser.sh`: 5 passed and separate executable smoke. **141 distinct tests** including recovery (91+32+7+3+5+3).
- Measured fixture archive: 116,752 bytes; instantaneous source PostgreSQL 5.23% CPU / 35.86 MiB memory, fresh restored target 4.60% / 30.01 MiB (Docker reported limit 31.25 GiB). Host query: 24 logical CPUs, 32,004 MiB total memory, Docker active. Snapshots only, not capacity benchmarks; no system/boot change.

No production deployment, backup schedule, real retention sweep or actual live service data. [Runbook](../OPS_RECOVERY.md).
