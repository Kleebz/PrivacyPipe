# Local fixture release candidate: 0.1.0-fixture.1

This is a **local development package, not a production pilot or public release**. Real broker adapters, provider authentication, live mailbox effects, an actual pilot, production restore operations and publication are still gated. Apache-2.0 licensing has been approved. No AI service or credentials are required. Optional browser previews are fictional, disconnected, and use the Playwright image only for test/development.

## Build locally

Linux x64, Docker with local Unix socket, .NET SDK 10.0.405, Node 26.14.0, npm 11.21.3. Run `scripts/build-release.sh`. The script uses locked NuGet/npm dependencies and the pinned Microsoft runtime and Playwright image digests in `deploy/release/`. It publishes into a fresh temporary staging directory with no repo checkout context, private config, key, backup, test data or debug symbols copied into the images. A manifest of per-file SHA-256 and image IDs is stored only in ignored `artifacts/release/`. Image tags are local `privacy-pipe-core:0.1.0-fixture.1` and `privacy-pipe-browser:0.1.0-fixture.1`. Each published executable directory includes the project LICENSE and NOTICE; images are labeled Apache-2.0. The third-party attribution and OS-image review in [THIRD_PARTY.md](THIRD_PARTY.md) remains a gate for public distribution. No upload.

## Install synthetic fixture development

Provision a private PostgreSQL and optionally an authenticated Temporal server using [PERSISTENCE.md](PERSISTENCE.md) and [TEMPORAL.md](TEMPORAL.md). The app container uses Linux host networking **only** to preserve the existing IPv4-loopback private API/DB/Temporal bindings; never enable an external listener or proxy. This is not an isolated production network boundary. Use a non-root host user and only protected directories with the named files, not your home directory. Use an empty synthetic profile store. Set the variables below using the fictional development provisioning guides:

- `PRIVACYPIPE_RUNTIME_UID=$(id -u)`, `PRIVACYPIPE_RUNTIME_GID=$(id -g)`
- `PRIVACYPIPE_DB_SECRET_DIRECTORY` (private directory with only application password file named `app`, **not** the DB admin credential), `PRIVACYPIPE_DB_PORT`
- `PRIVACYPIPE_AUTH_DIRECTORY` (private directory containing `operator.token`), `PRIVACYPIPE_OPERATOR_ID`, `PRIVACYPIPE_KEY_DIRECTORY`, `PRIVACYPIPE_ACTIVE_KEY_VERSION`
- `PRIVACYPIPE_API_PORT` (default 5080); choose an unused loopback port
- Optional worker profile: `PRIVACYPIPE_TEMPORAL_SECRET_DIR` with only client certificate/key and CA, `PRIVACYPIPE_TEMPORAL_PORT`.

Explicit migration, then app start:
```sh
docker compose -f deploy/release/compose.yaml run --rm --no-deps api --migrate
docker compose -f deploy/release/compose.yaml up -d --pull never api
```
Use the dashboard at the configured loopback address. API refuses a mismatched schema and never auto-migrates on startup. The optional `worker` profile connects to the separately provisioned authenticated Temporal server; the ordinary standard worker does not run synthetic test attempt workflows. The optional browser profile is network-none, non-root, no secret mounts, one explicit task on stdin and no live browsing. The core image also contains CLI, MCP and recovery executables; run them separately under the appropriate narrow credentials rather than sharing the API container configuration. MCP/manifest configuration needs explicit mounts, not broad inherited secrets. For independent purge manifest support add `-f deploy/release/compose.manifest.yaml` and configure the private independent marker directory and manifest-key directory containing `manifest.key`. Never mount that directory in the database or include it in database archives. See [recovery](OPS_RECOVERY.md).

## Manual updates and rollback

Check the reviewed release notes and source/version manifest manually; no auto-update, auto-pull or agent deployment. Verify the version, pins, available provenance, trust and compatibility; keep the prior binary/image and verified independent backups of application DB, field encryption keys and deletion markers. Stop API/worker and pause new activity before moving data or migrating, review the exact migration SQL and any Temporal history compatibility; restore to a fresh isolated database, verify keys and reconcile independent deletion markers before any activation. Use the explicit migration command only against the intended DB. Do not downgrade a changed schema in place. A binary rollback needs its matching schema; if unavailable restore the encrypted prior archive into a new isolated DB. Reconcile purges before activation. Production Temporal database backup/restore and a previously published version rollback are not verified. No real records should be installed in this candidate.

## Distribution cost and limits (checked 2026-12-10)

[GitHub standard hosted Actions runners](https://docs.github.com/en/actions/concepts/billing-and-usage) are currently free for public repositories; private-repository billing, larger runners, storage and quotas differ. [Runner specifications](https://docs.github.com/en/actions/how-tos/write-workflows/choose-where-workflows-run/choose-the-runner-for-the-job) and [Actions limits](https://docs.github.com/en/actions/reference/limits) still apply (standard public Linux x64 runner 4 CPU, 16 GB RAM, 14 GB disk). [GitHub Container registry billing](https://docs.github.com/en/billing/concepts/product-billing/github-packages) currently lists no charge for image storage/bandwidth. These terms may change; verify before enabling a repository or publishing a package. The project should not require central compute, provider subscriptions, secret storage or paid AI. Do not enable hosted or public services without owner approval.

The optional browser image uses the pinned Playwright test image for browser dependencies and the pinned 10.0.16 .NET runtime from the core base. The image is intentionally not intended for untrusted websites. In the test environment the core runtime reported that optional Kerberos/GSSAPI native support was absent; local PostgreSQL SCRAM authentication and migrations succeeded. Do not rely on this package for Kerberos or remote database authentication.

To enable the optional read-only MCP API credential, add `-f deploy/release/compose.mcp.yaml` with the MCP identity, explicit profile scope and dedicated `PRIVACYPIPE_MCP_AUTH_DIRECTORY` containing only `mcp.token`. Start the MCP stdio process separately with the same dedicated credential, no other application mounts. It has no network listener of its own. For all release bind mounts, provision directories explicitly; Compose will not create missing paths.
