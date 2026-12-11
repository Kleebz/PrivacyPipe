# 016 — Verification

- Read official identity/Graph guidance linked in [decision](../decisions/016-outlook-fixtures.md).
- `dotnet ef migrations add OutlookFixtureMailbox --project src/PrivacyPipe.Infrastructure --output-dir Persistence/Migrations --configuration Release --no-build` with ephemeral design-time secret: passed.
- `dotnet format PrivacyPipe.slnx --no-restore`, `dotnet build PrivacyPipe.slnx -c Release --no-restore`: passed, 0 warnings/errors.
- `dotnet test PrivacyPipe.slnx -c Release --no-build --no-restore --filter 'TestCategory!=Integration'`: 44/44 passed.
- `scripts/test-persistence.sh`: 22/22 passed (migration 1, pre-restart 17, API 1, after-restart 3). Added real PostgreSQL tests verifying missing credentials/no transport, scoped owner and dedicated account denial, encrypted token cache, protected cursor validation/commit/reopen, single cursor revision, rotation and transient refresh failure, bounded 429 read and rejected external cursor, invalid grant and cross-context revoke, mandatory synthetic outbox reservation, dry-run zero calls, 202 without receipt, empty lookup not proof, positive protected receipt and uncertain 503 duplicate suppression. All disposable resources removed.
- No actual Microsoft OAuth library/network/token request, mailbox connection or mail send; Graph-shaped fixture contracts only. Real-world provider behavior and consent revocation unverified. No new packages.
