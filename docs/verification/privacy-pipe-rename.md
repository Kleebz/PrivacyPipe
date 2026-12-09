# PrivacyPipe rename verification

The operator chose PrivacyPipe after the Foundation phase; the repository directory and intended remote slug are `privacy-pipe`. Solution, projects, assemblies, namespaces, migration model and schema, database names/roles, Compose names, environment variables, scripts, and active documentation were renamed. No product features were added. Prior verification documents preserve the historical commands as originally run.

From the renamed project root, with the pinned SDK on PATH and telemetry disabled:

| Command/check | Result |
|---|---|
| `dotnet --version` | 10.0.405 |
| `dotnet restore PrivacyPipe.slnx --locked-mode` | Passed after clean generated-output removal |
| `dotnet build PrivacyPipe.slnx -c Release --no-restore` | Passed; 0 warnings, 0 errors |
| `dotnet test PrivacyPipe.slnx -c Release --no-build --no-restore --filter 'TestCategory!=Integration'` | 4/4 passed |
| `dotnet format PrivacyPipe.slnx --verify-no-changes --no-restore` | Initial check flagged using-order changes in three test files; applied `dotnet format PrivacyPipe.slnx --no-restore`, reran build/tests and verification: passed |
| `bash -n scripts/test-persistence.sh deploy/init-db.sh` | Passed |
| `scripts/test-persistence.sh` | 4/4 passed, including database restart; all disposable resources cleaned |
| `dotnet list PrivacyPipe.slnx package --vulnerable --include-transitive` | No vulnerable packages reported |
| `dotnet tool restore`; `dotnet ef migrations has-pending-model-changes --project src/PrivacyPipe.Infrastructure --configuration Release --no-build` | Passed, no model changes pending |
| `dotnet ef database update --project src/PrivacyPipe.Infrastructure --configuration Release --no-build` twice using disposable base Compose project | Passed; one history entry in renamed schema; expected initial missing-history-table probe diagnostic |
| Git root, candidate file scan, active name references | Local root renamed, no active former-name references, no secrets or personal records added, no staging, commits or remote |

No previous development database containers/volumes existed under the former project name. Both integration and development-smoke disposable projects were removed. Item 003 remains untouched.
