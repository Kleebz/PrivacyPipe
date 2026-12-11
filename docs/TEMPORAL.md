# Local Temporal development

Temporal is a separate local orchestration service, with its own PostgreSQL instance, volume and non-superuser database role (two databases: workflow and visibility). It is not the application database. No UI, provider, browser, AI, actual communication or automated profile access is connected. The default worker registers only the ID-only inert fixture workflow. The separate synthetic-attempt queue (014) is an explicit isolated-test-only mode.

## Local service setup (manual; synthetic development only)

Prerequisites: the pinned .NET SDK, local Docker Engine/Compose, OpenSSL, and the exact Temporal server/admin-tools and PostgreSQL image references in `deploy/compose.temporal.yaml`. Pull these explicitly when reviewing versions; tests use already-cached images. Do not use a remote Docker context.

Create a **new** private directory outside the checkout, or reuse a previously provisioned directory with the same volume. Never regenerate database passwords against an existing volume.

```sh
install -d -m 0700 "$HOME/.local/share/privacy-pipe-dev"
export PRIVACYPIPE_TEMPORAL_SECRET_DIR="$HOME/.local/share/privacy-pipe-dev/temporal-secrets"
# Run once, when this directory does not yet exist:
scripts/create-temporal-secrets.sh "$PRIVACYPIPE_TEMPORAL_SECRET_DIR"
export PRIVACYPIPE_TEMPORAL_PORT=7233
export PRIVACYPIPE_TEMPORAL_NAMESPACE=privacypipe-local
docker compose -f deploy/compose.temporal.yaml up -d --wait --pull never temporal
docker compose -f deploy/compose.temporal.yaml run --rm --no-deps --pull never temporal-namespace
```

The database bootstrap creates a restricted local schema owner; the matching admin-tools image installs/upgrades both schemas before server startup. The namespace job waits for an authenticated frontend and creates the fixed namespace with 30-day closed-history retention (initial proposal). The server uses 512 history shards, fixed when the volume is first initialized. Do not modify this count in place. Start the standard worker separately after building Release:

```sh
dotnet src/PrivacyPipe.Worker/bin/Release/net10.0/PrivacyPipe.Worker.dll --check
dotnet src/PrivacyPipe.Worker/bin/Release/net10.0/PrivacyPipe.Worker.dll
```

The health command tests authenticated server health, not total system readiness; the worker runs in the foreground with bounded concurrency and a ten-second grace period. Ctrl+C or SIGTERM stops polling. The Compose database/server restart policy is `unless-stopped`; a host service manager can run the worker with the same environment and command after storage is unlocked and the local container engine is online. No service is installed automatically or started at login by this item. For local shutdown, stop the worker, then `docker compose -f deploy/compose.temporal.yaml stop` (keep the existing volume). For upgrades, review pinned images and schema migrations and make a verified backup first. Never delete the volume or down-migrate to solve a connection failure.

## Trust boundary

Only TCP 7233 is published, bound to 127.0.0.1; no database port. The database has a dedicated internal network. Frontend and internode TLS require certificates from the local private CA; clients must verify the server name `temporal`. Worker configuration accepts only loopback, a fixed local or isolated test namespace, and explicit external certificate files. No TLS bypass or plaintext fallback. The CA signing key is kept off containers and outside Git. Bind-mounted secrets are readable by non-root containers; the 0700 host directory protects them. Leaf certificates expire after 90 days: rotate manually using a reviewed plan before expiry. Do not expose the port, bridge it to a LAN, use the shared local CA for unrelated purposes, or give credentials to other users/agents. This is a single-operator trusted mTLS boundary, not fine-grained namespace RBAC; production certificate issuance/rotation, independent least-privilege claims and remote worker access are unimplemented.

## Isolated tests

After a Release build, run `scripts/test-temporal.sh`. It creates a distinct Compose project, loopback random port, unique fresh secrets (outside the repository), and a disposable PostgreSQL volume. It uses only synthetic IDs in the fixed test namespace. The test stops both the Temporal server and database, restarts the existing containers/volume, and resumes pending workflow state with a newly started worker. It removes only its own resources. `scripts/test-persistence.sh` tests the separate application database.

Reference: [Temporal small deployment guidance](https://docs.temporal.io/self-hosted-guide/small-deployment), [Temporal .NET SDK 1.22.0](https://github.com/temporalio/sdk-dotnet/releases/tag/1.22.0), [Temporal server 1.32.3](https://github.com/temporalio/temporal/releases/tag/v1.32.3).

### Synthetic workflows and virtual time

The expanded `scripts/test-temporal.sh` also provisions a second, independent application-test PostgreSQL instance and runs the synthetic attempt integration before/after restarting both database volumes and Temporal. The test-only worker mode (`--synthetic-test`) requires the harness-specific test namespace, flag and application DB credentials. It cannot use development app database/role or decrypt payloads. See [workflow decisions](decisions/014-synthetic-workflow.md).

For real SDK virtual-time tests on Linux x86-64, first explicitly obtain the upstream pinned 1.42.0 test server into the ignored artifacts directory:

```sh
scripts/fetch-temporal-test-server.sh
scripts/test-workflow-time.sh
```

The latter verifies the cached binary hash and never downloads a server during testing. Other platforms are currently unverified.

After building the local fixture release, `scripts/test-temporal.sh --release-image` also checks the versioned standard-worker image against the disposable authenticated test server, mounting only the client certificate, CA and private key; no app database/operator secrets are mounted.
