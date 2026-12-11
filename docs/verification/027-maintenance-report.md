# 027 — Maintenance report verification

- `dotnet build PrivacyPipe.slnx -c Release --no-restore`: final pass, 0 warnings/errors. Corrected an initial grouped-query range-variable compile error. Nullable timestamp migration generated with ephemeral design-time secret and applied.
- `dotnet test PrivacyPipe.slnx -c Release --no-build --no-restore --filter 'TestCategory!=Integration'`: 82 passed, including fingerprint/category/version and curated link validation.
- `scripts/test-persistence.sh`: 30 passed (1 migration, 24 infrastructure, 2 API, 3 restart). New test groups repeated fictional changed-procedure failures into one fingerprint, separates transient/unsupported/access restriction, shows an existing advisory without another call, gives configured known issue precedence, excludes raw fixture PII/evidence/identity IDs, denies cross-owner/revoked access. Actual API service role denied. No runtime code changes by agent, issue creation or public upload.
- Formatter completed, disposable database removed. Full browser/Temporal suites last passed in 026. Live community lookup, external issue reporting and agent-generated repair execution remain unavailable.
