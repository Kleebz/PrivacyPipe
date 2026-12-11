# Local operations and recovery

Synthetic development only; do not activate on real data. See [persistence](PERSISTENCE.md), [Temporal](TEMPORAL.md), and [browser fixtures](BROWSER_FIXTURES.md). Application and Temporal databases are independent and private. The API runs separately on loopback; standard worker uses authenticated local Temporal, browser preview is an optional offline process, live agent is disabled. The app never exposes an external sender. Start Docker after host storage is unlocked; provision secret mounts and DB/Temporal as documented, review migrations and health before starting API and workers. No BIOS/TPM or boot service changes are made by the project. Confirm Docker is available and private network listeners are correct before start. A stopped worker leaves queued Temporal tasks waiting; restart the worker and recheck current authorization, rather than repeat a potential effect.

Use worker `--check` for authenticated Temporal connectivity and `--status` for recent poller counts (null = unavailable observation, not online). The operator-only `/api/ops` reports actual local DB read, pause and build capabilities; API does not connect to workers, so it reports their liveness as not observed. Pause prevents new simulated contact reservations, with no live dispatch path.

## Disposable recovery rehearsal

```sh
scripts/test-recovery.sh
```

The script creates two random-named isolated test PostgreSQL servers, verifies the test-only role/database, makes an encrypted pre-purge archive on the source, purges a synthetic profile, seals a separate marker manifest, and restores the authenticated archive into the fresh target. Wrong key is rejected before plaintext. Target is stopped from any application activity while reconciling. No actual runtime database, volume, key or backup is touched. Source and destination resources are removed afterwards.

## Required production restore discipline (not automated)

- Treat archive encryption and field encryption as separate keys and use a separately protected current deletion-manifest key. Retain old field keys until all corresponding data and backups expire. Do not commit archive, marker manifest or key files; store them in protected locations; independent backup of keys is essential.
- Default archive expiry 30 days, configurable at sealing. A restored archive is accepted only when authenticated and unexpired. Physically remove expired copies according to the operator's reviewed policy, including snapshots/offline copies; a date alone does not delete a file. Preserve deletion markers at least until every backup that may contain deleted data is gone. Keep marker manifest independent of the DB backup; a stale or missing manifest is a reason not to restore. Maintain and verify the latest authenticated manifest after each purge before declaring recovery readiness.
- Use only trusted reviewed dumps from your own app schema; [PostgreSQL warns that restore executes source-defined code](https://www.postgresql.org/docs/18/app-pgdump.html). Never restore a third-party archive.
- Restore into a fresh quarantined instance (not a running DB) with app/API/worker processes stopped. Authenticate archive and verify schema/migrations. Set global pause using trusted local maintenance, merge the independently authenticated current marker manifest and reconcile before permitting data reads or worker startup. Validate remaining protected data, verify no purged rows or queued IDs, then explicitly review resume. Already-exported packages and provider copies are outside local deletion guarantees.
- The bounded recovery codec accepts local stdin/stdout archives only; no unattended backup scheduler or production restore CLI is enabled. Larger archives, production key rotation, independently durable marker export automation, Temporal backup/restore, service-manager deployment and rollback rehearsal require further review.

Actual fixture tests and resource snapshots: [030 verification](verification/030-ops-recovery.md).
