# 010 — Verification

- `dotnet ef migrations add CaseAttempts --project src/PrivacyPipe.Infrastructure --output-dir Persistence/Migrations --configuration Release --no-build`: passed, with ephemeral design-time secret.
- `dotnet format PrivacyPipe.slnx --no-restore`: passed.
- `dotnet build PrivacyPipe.slnx -c Release --no-restore`: passed, 0 warnings/errors.
- `dotnet test PrivacyPipe.slnx -c Release --no-restore --no-build --filter "TestCategory!=Integration"`: 36/36 passed.
- `scripts/test-persistence.sh`: 16/16 passed (migration setup 1, pre-restart 12, API 1, after-restart 2). New tests assert concurrent canonical organization attachment, repeat deduplication, invalid transitions, stale revisions, separate NoRecord/verification facts, fresh-vs-cached/ambiguous recurrence, ownership and history before and after a real PostgreSQL restart. Disposable resources removed.
- Local synthetic fixtures only; no provider calls or actual external submission. Production behavior, backup/restore and live verification remain untested.
