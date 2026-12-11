# 003 — Profile domain verification

- `dotnet restore PrivacyPipe.slnx` and `dotnet restore PrivacyPipe.slnx --locked-mode`: passed.
- `dotnet ef migrations add IdentityProfiles --project src/PrivacyPipe.Infrastructure --output-dir Persistence/Migrations --configuration Release --no-build` with a generated temporary design-time secret file: passed.
- `dotnet build PrivacyPipe.slnx -c Release --no-restore`: first domain-test compile caught a nullable diagnostic; corrected by explicitly redacting identifying type string representations. Rerun passed with 0 warnings/errors.
- `dotnet test PrivacyPipe.slnx -c Release --no-build --no-restore --filter 'TestCategory!=Integration'`: 11/11 passed (7 new domain cases and 4 regressions).
- `scripts/test-persistence.sh`: 6/6 real PostgreSQL integration tests passed; upgrade from Foundation, repeat migration, restricted test role, sanitized connection failure, independent profile/owner reads with historical data, edit conflict/revocation, and database restart. The test-only codec was used for fictional records; no runtime plaintext fallback exists. All disposable resources removed.
- `dotnet format PrivacyPipe.slnx --verify-no-changes --no-restore`: initial generated migration encoding warning; applied formatter then reran successfully.
- `dotnet list PrivacyPipe.slnx package --vulnerable --include-transitive`: no vulnerable packages reported.
- `git diff --check`: passed, scope review: no real profiles, no new application package or external integration. No staging/commit of Identity changes.

Profile matching across broker records is future item 008; this item verifies profiles are not mixed by storage and authorization scope. Recovery convention in [PERSISTENCE.md](../PERSISTENCE.md): backup before future data-bearing upgrades; never roll back/drop active data blindly.
