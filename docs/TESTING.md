# Testing and quality gates

## Test pyramid
- Unit tests: pure domain rules (matching, dates, transitions, policy, recurrence, retention, redaction), table-driven boundary cases with injectable clock.
- Integration tests: isolated PostgreSQL migrations, uniqueness under concurrent transactions, outbox and recovery, provider fakes and synthetic fixtures. Timeouts and failure injection; tests do not rely on network availability.
- Temporal workflow tests: virtual time, signals before/after waits, repeated signals, worker unavailable, restarts, cancellation/revocation, retry safety, workflow compatibility/replay. Verify no private payloads in history.
- Contract tests: all C# adapter capabilities, result shapes, approved destination policy, failure classifications and sanitized output; HTML/email fixtures fictional and reviewed.
- UI/API tests: auth, profile scope, correct states/outcomes, accessibility, redaction, settings and pending actions. Thin CLI/MCP use the same policy path.
- End-to-end: fake broker and fake mailbox, test whole flow including duplication, restart, no-record result, verified republication, failure and approval. Default dry-run independently enforced at egress.
- Live pilot only after explicit operator approval of profile, destinations, channel and payload, with limited volume. Cannot substitute for automated tests.

## Quality gates for each item
Run build, targeted tests, regression suites relevant to modified code, format/lint, and diff review. Tests must assert observable behavior and include at least one negative path when applicable. No broad sleep-based synchronization or paid model dependency in CI. Record actual commands and outcomes; inability to run is a blocker, not a pass. Any migration requires upgrade test and documented recovery. Preserve backward compatibility with existing in-flight workflows or provide reviewed migration strategy.

## Release gates
Fresh installation and upgrade; recover after reboot and unavailable worker; restore encrypted backup; authorization and dry-run tests; safe default configuration; no raw personal data in repository/image/logs; pinned versions and reproducible documented build; security review and rollback rehearsal; representative operator-approved pilot. Human approval before publication. No automatic code edits.

## Local CI-equivalent gates

The public CI definition in [ci.yml](../.github/workflows/ci.yml) is intentionally build/test-only, using pinned official GitHub actions on an ephemeral Linux runner with read-only repository permissions, no repository/provider secrets, no uploads and no publishing/deployment. Pull requests run the fixture suites; the manual workflow also builds/tests local versioned packages and compares repeat build results. Hosted execution remains unverified until there is an authorized repository.

From the root with pinned .NET/Node/npm and Linux Docker, Python 3, OpenSSL, uuidgen and iproute2 installed:

```sh
scripts/check-ci.sh build
scripts/provision-fixture-tests.sh
scripts/check-ci.sh integration
scripts/check-ci.sh release
```

Provisioning obtains only the pinned public images, checksum-verified Temporal test server, and Playwright fixture runtime, after locked restore. Use [browser fixture instructions](BROWSER_FIXTURES.md) for OS library requirements. The release step also obtains the pinned base images if necessary. No real accounts or profile fixtures are needed. The scripts require a local Docker socket; use sufficient disk space and an isolated environment. Only the test-created disposable volumes/containers are removed. Do not run on a production or private-data-bearing host intended for live workloads.

Unit/browser/UI tests run in a loopback-only network namespace through `scripts/with-offline-network.sh`. On the hosted Ubuntu 24.04 runner, an explicit hosted-only path creates that namespace and drops privileges and environment before test execution (no host security setting is changed); on a local Linux host, use the existing unprivileged namespace path. If the isolation setup cannot run, the gate fails; never run an online fallback. Hosted setup is not yet exercised. See [public readiness](PUBLIC_READINESS.md) for the actual verification matrix and [contributor example](ADAPTERS.md).
