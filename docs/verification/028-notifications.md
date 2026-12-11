# 028 — Notification verification

- `dotnet build PrivacyPipe.slnx -c Release --no-restore`: passed, zero warnings/errors; local digest/config/urgency migration generated with ephemeral design-time secret and applied.
- `dotnet test PrivacyPipe.slnx -c Release --no-build --no-restore --filter 'TestCategory!=Integration'`: 84 passed, including DST repeated/skipped local time and invalid/missing channel.
- `scripts/test-persistence.sh`: 31 passed (1 migration, 25 infrastructure, 2 API, 3 restart). New virtual-clock test races two independent coordinators, verifies one daily/weekly/urgent slot, exact no-record versus removal counts, PII-free summary, unavailable/no config, failure non-retry, next-day digest and urgent cross-day dedup, new urgent action, owner isolation and unrelated synthetic removal progress despite failed delivery.
- Formatter completed. All mail effects remain fictional/in memory; no implicit scheduling or real recipient configuration. Live notification provider and production delivery remain unverified.

## Full 023–028 regression

- Locked restore, Release build (0 warnings/errors), formatting verification, EF model consistency and current NuGet vulnerability check across 15 projects passed.
- Network-namespace unit suite 84/84 and virtual-time workflow suite 3/3 passed (VSTest temporary-directory diagnostic only). Real browser suite 5/5 plus process smoke passed with no external routes. Real Temporal suite 7/7 passed with repeated migration setup, actual database/server/worker restarts. Including 31 persistence/API tests: **130 distinct passed**.
- Supplemental privacy scan of 349 candidate repository text files: no private-key blocks, common live-token patterns, personal absolute paths or non-fictional emails; known psql password-variable expression only. Browser runtime under ignored artifacts. No staged files, new commits or remote. No real account connection or external effects.
