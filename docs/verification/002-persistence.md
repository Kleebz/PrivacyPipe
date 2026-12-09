# 002 — Persistence verification

Historical verification from before the PrivacyPipe rename; commands and project names are retained as originally executed.

Test environment: Linux, .NET SDK 10.0.405/runtime 10.0.16, Docker Engine 29.10.1, Compose 5.8.1, PostgreSQL 18.7 official pinned image. Commands run from the project root with the local SDK on PATH and tool telemetry disabled. No production database, real data, or personal credentials were used.

| Command/check | Actual result |
|---|---|
| `dotnet tool restore` | Restored pinned EF tool 10.0.16 |
| `dotnet restore DeleteMe.slnx` and `dotnet restore DeleteMe.slnx --locked-mode` | Passed; both new project lock files generated and verified |
| `dotnet build DeleteMe.slnx -c Release --no-restore` | Passed; 0 warnings, 0 errors |
| `dotnet test DeleteMe.slnx -c Release --no-build --no-restore --filter 'TestCategory!=Integration'` | Passed, 4/4 units including both 001 regression tests |
| `dotnet format DeleteMe.slnx --verify-no-changes --no-restore` | Passed |
| `bash -n scripts/test-persistence.sh deploy/init-db.sh` | Passed |
| `scripts/test-persistence.sh` | Passed twice; 3/3 migration, role/isolation and redacted failure tests plus 1/1 persistence-after-restart test each time. Disposable containers, networks, secrets, and volumes cleaned. |
| `dotnet list DeleteMe.slnx package --vulnerable --include-transitive` | No vulnerable packages reported by configured sources in all four projects |
| `unshare --user --map-root-user --net bash -c 'set -e; ip link set lo up; dotnet test DeleteMe.slnx -c Release --no-build --no-restore --filter "TestCategory!=Integration"'` | Passed 4/4 with no external network routes; VSTest reported its temporary-artifacts fallback diagnostic (exit 0) |

Using a **separate disposable** project name with the base development Compose file, synthetic secret files and a random loopback port, also verified:

- `docker compose --env-file /dev/null --project-name <unique-test-project> -f deploy/compose.yaml config --quiet` and `up -d --wait --wait-timeout 60 --pull never`: passed, healthy on the pinned image.
- `dotnet ef migrations has-pending-model-changes --project src/DeleteMe.Infrastructure --configuration Release --no-build`: no pending changes.
- `dotnet ef database update --project src/DeleteMe.Infrastructure --configuration Release --no-build`: applied Foundation on fresh DB, then repeated successfully with no pending migrations. EF's first history-table probe logged the expected missing-table query diagnostic; application succeeded and the history had exactly one entry. An initial invocation mistakenly used `-c Release` (EF interprets `-c` as context), exited 1 and was corrected; disposable resources cleaned after both attempts.
- `docker compose ... exec -T db psql -U postgres -d deleteme -v ON_ERROR_STOP=1 -At -c 'SELECT count(*) FROM deleteme."__EFMigrationsHistory"'`: returned 1.
- Query of `pg_roles` verified `deleteme_app` is not superuser and cannot create databases or roles. Test project privilege assertions cover additional restrictions.
- `docker compose ... down --volumes --remove-orphans`: removed only disposable test project resources. `docker ps -a` and `docker volume ls` confirmed no remaining ephemeral projects.

No earlier product schema exists to upgrade; fresh migration, idempotent repeat startup and actual database restart were tested. Recovery guidance is in [PERSISTENCE.md](../PERSISTENCE.md). Production operations, real data, encrypted backups, remote TLS, and other OS/CI runners remain outside this phase.

Source/diff review: no domain code, real outbound communication, runtime credentials or personal records added. `git check-ignore` confirmed sample credential/data/SDK/build paths are excluded; candidate-file pattern scan checked 80 files, with two reviewed non-secret matches (a synthetic test password and a psql variable reference) and no unexplained findings. Pattern scanning is not a guarantee. No files staged, no commits or remote.
