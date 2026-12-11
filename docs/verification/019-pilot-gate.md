# 019 — Verification

- `dotnet build PrivacyPipe.slnx -c Release --no-restore`: passed, 0 warnings/errors.
- `dotnet format PrivacyPipe.slnx --verify-no-changes --no-restore`: passed.
- `dotnet test PrivacyPipe.slnx -c Release --no-build --no-restore --filter 'TestCategory!=Integration'`: 57/57 passed.
- `scripts/test-persistence.sh`: 24/24 app integration passed.
- `scripts/test-temporal.sh`: 6/6 real Temporal tests passed with the repeated app migration setup. New two-part gate covers reviewed directory capture/preview, two scoped high matches, unconditional live denial, synthetic plan, exactly one reservation, default dry-run zero transport calls, mocked 202 and 503, no blind retry, positive protected receipt, deduplicated correlated reply, duplicated wakes while worker offline, actual server + two DB + worker restart, Removed and NoRecord outcomes and single confirmed intent/two inbox events each. All test resources removed.
- `git diff --check`: passed. No new dependency/schema/production provider or actual broker/data. Prior virtual-time and security checks documented in [018](018-pilot-fixtures.md); final milestone will rerun these.
- [Pilot gate](../PILOT_GATE.md): synthetic gate exercised; live pilot blocked/unverified; no real destination/payload selected or authorized.
