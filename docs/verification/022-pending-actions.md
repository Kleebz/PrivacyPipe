# 022 — Pending actions and milestone verification

2026-12-09 (local date). Final synthetic/local milestone 019–022.

## Acceptance

- Durable, typed, owner-scoped actions with an exact current profile/attempt/fictional destination and expiry. Existing correlated fixture response review carries the minimized protected evidence reference into the queue.
- Integration tests cover concurrent duplicate approval, incorrect evidence/destination, missing explicit sensitive binding, unauthorized owner, rejected/expired review, approved-but-expired review, pause on resume, revoke after approval, and unaffected second case. No additional contact reservation was created by review.
- Actual private Kestrel/API tests verify anonymous/service/cross-owner denial, bounded minimized list, explicit audited evidence reference read, approval conflict, no-store headers, revocation and redacted logs.
- Actual local Temporal test stops the worker, persists approvals, revokes one profile, sends duplicate empty wake signals, restarts the worker, and proves the authorized case resumes while the revoked case cancels. The full harness also restarts both PostgreSQL databases and Temporal and verifies existing restart regressions. No live provider, document upload, or external effect.

## Commands and results

- `dotnet restore PrivacyPipe.slnx --locked-mode`: passed, all 13 projects.
- `dotnet build PrivacyPipe.slnx -c Release --no-restore`: final pass, 0 warnings/errors.
- `dotnet test PrivacyPipe.slnx -c Release --no-build --no-restore --filter 'TestCategory!=Integration'`: 65 passed.
- `scripts/test-persistence.sh`: final pass, 27 tests (1 migration setup, 21 infrastructure, 2 API, 3 after actual PostgreSQL restart).
- `scripts/test-temporal.sh`: 7 real Temporal integration tests passed (plus repeated app migration setup).
- `scripts/test-workflow-time.sh`: 3 passed. **102 distinct tests passed**, excluding repeated migration setup.
- `dotnet format PrivacyPipe.slnx --verify-no-changes --no-restore`: passed.
- `dotnet ef migrations has-pending-model-changes --project src/PrivacyPipe.Infrastructure --configuration Release --no-build` with ephemeral design-time credential: no pending changes.
- `dotnet list PrivacyPipe.slnx package --vulnerable --include-transitive`: no vulnerable packages reported by the current NuGet source across 13 projects.
- `unshare --user --map-root-user --net bash -c 'set -e; ip link set lo up; dotnet test PrivacyPipe.slnx -c Release --no-build --no-restore --filter "TestCategory!=Integration"; scripts/test-workflow-time.sh'`: 65 unit and 3 virtual-time passed without external routes; VSTest temporary-directory diagnostic only.
- Initial test compilation needed a test-only fixture project reference. The new real-clock test initially sampled observation/source timestamps separately; fixed by capturing once. Regression exposed shared global daily-reservation counters interacting with future-dated fixture calendars; isolated the new synthetic fixture dates and kept the existing policy and regression assertions unchanged. Final full suites passed.
- `git diff --check`: passed. Supplemental candidate-text privacy scan found no private-key blocks, common live-token prefixes, personal absolute paths or non-fictional emails; known psql password-variable expression only. This is not a release-grade secret audit. No staging, commits, remotes or remaining disposable test resources.

## Remaining boundaries

The API returns an opaque wake hint and the explicitly connected local synthetic Temporal client sends the signal; no implicit provider or scheduler activation. Production notification delivery, browser sessions, live Microsoft identity-library/Graph client, actual reviewed broker procedures, real adapters and live pilot remain unimplemented/unverified. Approval does not grant external disclosure permission or implement document transmission.
