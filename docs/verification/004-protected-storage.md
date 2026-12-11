# 004 — Protected storage verification

- `dotnet ef migrations add ProtectedStorage --project src/PrivacyPipe.Infrastructure --output-dir Persistence/Migrations --configuration Release --no-build` with temporary synthetic design-time secret: passed.
- `dotnet restore PrivacyPipe.slnx --locked-mode`: passed; no new crypto package.
- `dotnet build PrivacyPipe.slnx -c Release --no-restore`: passed, 0 warnings/errors.
- `dotnet test PrivacyPipe.slnx -c Release --no-build --no-restore --filter 'TestCategory!=Integration'`: 15/15 passed. Added fresh nonce, scope/purpose binding, tamper/plaintext rejection, version rotation, missing-key and restrictive key-file mode tests.
- `scripts/test-persistence.sh`: 8/8 real PostgreSQL integration cases passed, including per-migration upgrades Foundation → IdentityProfiles → ProtectedStorage, repeat startup, restart, real encrypted profile/evidence round-trip, profile and evidence authorization denial, lost-key failure audit, and captured EF logs/raw stored field verification. Synthetic credentials and test projects cleaned.
- `dotnet format PrivacyPipe.slnx --no-restore` then `dotnet format PrivacyPipe.slnx --verify-no-changes --no-restore`: passed.
- `dotnet ef migrations has-pending-model-changes --project src/PrivacyPipe.Infrastructure --configuration Release --no-build`: no pending model changes.
- `dotnet list PrivacyPipe.slnx package --vulnerable --include-transitive`: none reported; `git diff --check`: passed.
- Diff and security review: no real keys or identifiers, no plaintext fallback, no outbound document or reference retrieval. No existing synthetic plaintext records to migrate outside disposed 003 test DBs. Key rotation and recovery guidance documented; actual bulk re-encryption and production encrypted backup recovery are not implemented here.
