# 011 — Verification

- `dotnet ef migrations add LocalOutboundPolicy --project src/PrivacyPipe.Infrastructure --output-dir Persistence/Migrations --configuration Release --no-build`: passed with ephemeral design-time secret.
- `dotnet format PrivacyPipe.slnx --no-restore`: passed.
- `dotnet build PrivacyPipe.slnx -c Release --no-restore`: passed, 0 warnings/errors.
- `dotnet test PrivacyPipe.slnx -c Release --no-build --no-restore --filter "TestCategory!=Integration"`: 38/38 passed, including exact 14-day and stricter broker/deadline boundaries, reminder limits, stale/forbidden basis, disclosure, stop/pause, quota and live-disabled rules.
- `scripts/test-persistence.sh`: 17/17 passed (migration setup 1, pre-restart 13, API 1, after-restart 2). New integration test uses separate contexts and profiles in a common organization to test atomic quotas; verifies global quota, rolling window, pause, forbidden channel, revocation after an eligible check, initial deduplication, stale evidence and sticky stop. Disposable resources removed.
- Real broker metadata/approval, live activation, standalone inquiry creation and external egress deliberately not tested/implemented.
