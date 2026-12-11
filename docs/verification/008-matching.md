# 008 — Matching verification

- `dotnet build PrivacyPipe.slnx -c Release --no-restore`: passed, 0 warnings/errors.
- `dotnet test PrivacyPipe.slnx -c Release --no-build --no-restore --filter 'TestCategory!=Integration'`: 35/35 units passed, including eight synthetic labeled matcher tests (name-only, exact corroboration, alias/address, contradiction, masked/missing, stale/unknown/future, historical/partial address, reproducibility and scope/other profile).
- `dotnet format PrivacyPipe.slnx --verify-no-changes --no-restore`, `git diff --check`: passed. No dependency/schema changes; prior integration regression passed at 006, final run at 009.
- Review: pure in-memory comparisons; no live data, network, AI, confidence percentage or automatic actions. Thresholds are proposals based on synthetic test cases, not population-validated.
