# Local persistence development

This is a development-only PostgreSQL setup. No real identity records belong in it. Profile fields and evidence references have authenticated field protection; production deployment, TLS configuration, disk/backup encryption and backup automation are not supplied yet.

## Prerequisites

- Pinned .NET SDK from [global.json](../global.json); run the [development commands](../README.md#development).
- Local Docker Engine and Docker Compose, plus Bash and OpenSSL for the Linux test harness.
- PostgreSQL 18.7 image, content-pinned in [deploy/compose.yaml](../deploy/compose.yaml). Obtain that image once if it is not cached:

```sh
docker pull postgres:18.7-alpine@sha256:b6972e1115a4ff8eba5d7f7d19184926d1e16d7d1136ae1e1a7ebf286da0f015
dotnet tool restore
```

## Start a local development database

Create the two secret files in an operator-controlled directory **outside the repository**. Keep the enclosing directory accessible only to your user. Docker file secrets are bind mounts, so files must be readable by the PostgreSQL user inside the single database container; the protected host directory prevents access by other nonprivileged host users.

```sh
secret_dir="$HOME/.local/share/privacy-pipe-dev/secrets"
install -d -m 0700 "$secret_dir"
export PRIVACYPIPE_DB_ADMIN_PASSWORD_FILE="$secret_dir/admin"
export PRIVACYPIPE_DB_APP_PASSWORD_FILE="$secret_dir/app"
for file in "$PRIVACYPIPE_DB_ADMIN_PASSWORD_FILE" "$PRIVACYPIPE_DB_APP_PASSWORD_FILE"; do
  if [ ! -e "$file" ]; then
    (umask 077; openssl rand -hex 32 > "$file")
    chmod 0444 "$file"
  fi
done
export PRIVACYPIPE_DB_PORT=55432

docker compose -f deploy/compose.yaml up -d --wait --pull never
dotnet ef database update --project src/PrivacyPipe.Infrastructure --configuration Release
```

Choose another available local port if necessary. The default Compose project is `privacy-pipe-dev`; its persistent volume is separate from all tests. PostgreSQL publishes its port only on 127.0.0.1. The administrator bootstraps a non-superuser application role, `privacypipe_app`, restricted to the `privacypipe` database and application schema. The application role owns that schema so it can apply local migrations, but cannot create another database or role. The bootstrap admin password is not used by EF. Passwords are read from files instead of committed configuration or command-line arguments. Remote/production connection and migration-role separation are future decisions; do not expose this database on a public/LAN address.

To stop without losing local data:

```sh
docker compose -f deploy/compose.yaml stop
```

Keep the original secret files for that volume. The official image's initialization script runs only for a new volume; changing password files does not rotate existing database roles.

## Migration convention

EF Core uses timestamped, named migrations and a model snapshot in `src/PrivacyPipe.Infrastructure/Persistence/Migrations/`. The initial baseline intentionally contains no tables for product features; the Identity phase adds profile, protected evidence-reference and audit tables, Discovery adds the reviewed registry, run summaries and protected derived observations; Core workflow adds scoped cases, attempts, attachment/history tables, simulation policy decisions/controls, and durable local action intents/events and explicit synthetic attempt plans/inbox events. The 016–017 fixture mailbox migrations add encrypted synthetic credentials, cursor checkpoints, receipt metadata, and minimized incoming records. Temporal workflow/visibility persistence is a separate PostgreSQL instance described in [TEMPORAL.md](TEMPORAL.md). Bootstrap creates the application schema; EF records the baseline in `privacypipe."__EFMigrationsHistory"`.

For future model changes, generate and inspect a new migration, its snapshot and the SQL before applying. Never edit an already-applied migration or substitute `EnsureCreated` for migrations.

```sh
dotnet ef migrations add ExampleChange --project src/PrivacyPipe.Infrastructure --output-dir Persistence/Migrations
dotnet ef migrations script --project src/PrivacyPipe.Infrastructure
dotnet ef migrations has-pending-model-changes --project src/PrivacyPipe.Infrastructure
```

The design-time factory requires the explicit application password-file setting and uses the local port only. Generating migration files does not require a running server. For startup, the infrastructure migration runner checks connectivity, applies pending migrations with cancellation and bounded command/connect timeouts, and reports sanitized connection and migration failures. No automatic down-migration or database deletion. For future upgrades involving data, take a verified backup and review the migration/restore plan before applying. If a migration fails, keep the volume, diagnose the error and review the history before retrying. If bootstrap fails, review the error and repair or explicitly replace only a confirmed empty development volume; never remove an existing data volume blindly.

## Isolated integration tests

After a successful Release build, run `scripts/test-persistence.sh`. It uses the cached image with `--pull never`, a randomized Compose project and port, a dedicated test-only database and role, and password files generated outside the repository. The test connection verifies the database name and current role before migrating. No test takes a runtime connection string or executes a database drop. The harness applies migrations in order, runs protected-storage and localhost API integration tests, stops/restarts its own container to test persistence, then removes its disposable project and secrets. No development volumes are accessed or removed.

Unit tests never require Docker: `dotnet test PrivacyPipe.slnx -c Release --no-build --no-restore --filter 'TestCategory!=Integration'`.

## Protected storage keys

Before running application services that access profile/evidence values, provision protected keys on the local Unix host (never in the repository or database):

```sh
key_dir="$HOME/.local/share/privacy-pipe-dev/keys"
install -d -m 0700 "$key_dir"
if [ ! -e "$key_dir/key-v1.bin" ]; then
  (umask 077; openssl rand 32 > "$key_dir/key-v1.bin")
fi
chmod 0600 "$key_dir/key-v1.bin"
export PRIVACYPIPE_KEY_DIRECTORY="$key_dir"
export PRIVACYPIPE_ACTIVE_KEY_VERSION=1
```

These are random binary keys, not passphrases. Do not overwrite an existing key, print it, store it in Git, or copy it into database backups. See [protection and rotation decisions](decisions/004-protected-storage.md). Production backup/restore remains a later work item. Development is for synthetic data only.
