# 006 — Registry verification

- `dotnet ef migrations add BrokerRegistry --project src/PrivacyPipe.Infrastructure --output-dir Persistence/Migrations --configuration Release --no-build` with generated temporary design-time file: passed.
- `dotnet restore PrivacyPipe.slnx --locked-mode`, `dotnet build PrivacyPipe.slnx -c Release --no-restore`: passed (0 warnings/errors).
- `dotnet test PrivacyPipe.slnx -c Release --no-build --no-restore --filter 'TestCategory!=Integration'`: 23/23 passed (3 new validation tests).
- `scripts/test-persistence.sh`: initial import integration case failed on a serialization conflict between independent concurrent test imports; replaced unnecessary serializable isolation with atomic read-committed transactions and uniqueness/FK constraints, then reran. Final 11/11 integration tests passed, including identical reimport, verified alias resolution, conflicts and rollback, prior migration upgrade and restart, profile/protection/API regression. Both disposable databases cleaned.
- `dotnet format PrivacyPipe.slnx --no-restore`, `dotnet format PrivacyPipe.slnx --verify-no-changes --no-restore`, `git diff --check`: passed. No new dependency or external connectivity. Reviewed relevant migration.
- Only fictional source metadata was imported; no public-source fetching, real broker metadata approval or live query. Actual reviewed seed remains future/operator work.
