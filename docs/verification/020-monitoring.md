# 020 — Monitoring verification

2026-12-09: local fictional scheduling only.

- `dotnet build PrivacyPipe.slnx -c Release --no-restore`: passed, 0 warnings/errors.
- `dotnet test PrivacyPipe.slnx -c Release --no-build --no-restore --filter 'TestCategory!=Integration'`: 64 passed, 0 failed, including seven cadence/absence cases.
- `scripts/test-persistence.sh`: 25 passed (1 migration setup, 20 infrastructure, 1 API, 3 after actual disposable PostgreSQL restart). New monitoring test exercises competing claims, missing run, owner isolation, registry minimum, pause, duplicate completion, reuse of open case, verification timing, stale recurrence prevention, 60/90-day absence and unavailable reset, and revocation.
- `dotnet format PrivacyPipe.slnx --no-restore`: completed. Migration generated against ephemeral design-time credentials; disposable database and volume removed.

No live polling or broker-specific rate-limit review. Fixture scan claims are explicit and do not execute a request; production monitoring activation and real source permissions remain unverified.
