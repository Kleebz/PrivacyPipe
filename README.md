# PrivacyPipe

**PrivacyPipe — an open-source, self-hosted personal privacy pipeline.**

> **Development candidate only.** This version exercises fictional fixtures, not real broker removals. No provider credentials or actual personal data should be supplied. A live pilot and public distribution require separate review.

PrivacyPipe is an in-development self-hosted privacy automation application for authorized personal data removal. The project is licensed under [Apache 2.0](LICENSE); repository and package publication are awaiting separate approval. Started by Kleebz, with attribution in [NOTICE](NOTICE). The current implementation includes the C# foundation, PostgreSQL, authorized identity profiles, encrypted storage, private authenticated API, reviewed broker metadata, fixture-only adapter contracts, deterministic matching, a bounded offline discovery pipeline, case/attempt lifecycle, centralized dry-run policy, durable local intent history, private Temporal hosting, a synthetic workflow, fake mailbox and offline Outlook-shaped provider/response contracts, representative fictional broker adapters, local monitoring and review, retention and encrypted recovery, a Svelte dashboard, narrow CLI/MCP clients, and versioned fixture packaging. Development/testing uses fictional data only; no live broker communication or external provider operations exist.

## Development

Use the exact .NET 10 LTS SDK version in [global.json](global.json) (10.0.405). Obtain it from the [official .NET downloads](https://dotnet.microsoft.com/download/dotnet/10.0) and make it available on your PATH. A repository-local SDK in the ignored `.dotnet/` directory is also supported; on Linux/macOS, run `export PATH="$PWD/.dotnet:$PATH"` if using that installation.

From the repository root, run these commands in order (POSIX shell):

```sh
export DOTNET_CLI_TELEMETRY_OPTOUT=1
export DOTNET_GENERATE_ASPNET_CERTIFICATE=false
dotnet --version
dotnet restore PrivacyPipe.slnx --locked-mode
dotnet build PrivacyPipe.slnx -c Release --no-restore
dotnet test PrivacyPipe.slnx -c Release --no-build --no-restore --filter 'TestCategory!=Integration'
dotnet format PrivacyPipe.slnx --verify-no-changes --no-restore
```

The initial restore needs access to NuGet.org; the build, unit tests and formatting checks use restored packages and do not require external application services, credentials, profile data, or an AI provider. For persistence integration tests, use the disposable local PostgreSQL harness described below. Windows developers can set the equivalent environment variables in PowerShell.

The application library keeps domain logic independent of external providers. Persistence uses EF Core 10 and the Npgsql PostgreSQL provider. All projects track NuGet lock files with exact direct package versions. The EF migration CLI is pinned in the local .NET tool manifest. Update the SDK and dependencies deliberately, review the changes and vulnerability advisories, regenerate lock files with `dotnet restore PrivacyPipe.slnx --force-evaluate`, then rerun the checks above. Do not add private package feeds or credentials to repository configuration.

Keep local configuration, credentials, keys, profile data, evidence, backups and diagnostics outside the repository. The ignore rules are defense in depth, not a substitute for reviewing files and diffs before staging or publishing. Use fictional fixtures only. Review the repository contents and commit identity before public release.

## PostgreSQL development and integration tests

See [Persistence development](docs/PERSISTENCE.md) for local Compose setup, secret files, migrations and recovery. For the isolated integration suite, after the Release build and obtaining the pinned PostgreSQL image, run:

```sh
scripts/test-persistence.sh
```

The harness starts a distinct database and application role in a unique disposable Docker Compose project, with generated synthetic credentials, a loopback-only random port, and an independent volume. It tests migration, role restrictions, connection failure, scoped profiles, protected storage, authenticated local API behavior, fictional registry/discovery, concurrent case/attempt and intent reservations, policy controls, synthetic uncertainty recovery, and restart, then removes only its own test resources. It never uses the development database.

## Private API

See [API development and authentication](docs/API.md) for local-only setup, protected credentials, endpoint contracts, and the trust model. No outbound operation is available.

## Discovery pipeline

See [Discovery development](docs/DISCOVERY.md) for reviewed metadata, fixture adapter contracts, classification, persistence and dry-run boundaries. No live source or dispatch is enabled.

## Core workflow foundation

The local application libraries now persist cases and attempt generations, enforce central simulation eligibility, and retain deduplicated intent and uncertainty history. Ordinary dry runs never perform a send. See [case lifecycle](docs/decisions/010-case-attempt.md), [policy](docs/decisions/011-policy.md), and [outbox](docs/decisions/012-outbox.md) for constraints and decisions. No external provider is connected; ordinary dry-run never invokes the fake provider.

## Local Temporal and synthetic email

See [Temporal development](docs/TEMPORAL.md) for the authenticated local server, separate persistence, standard worker and isolated restart/virtual-time tests. The synthetic attempt worker is intentionally limited to test databases and namespaces. The [fixture email contract](docs/decisions/015-fake-mailbox.md) covers only the in-memory mailbox and typed result/cursor validation; no real sender or mailbox access. The [Outlook fixture integration](docs/decisions/016-outlook-fixtures.md) and [response handling](docs/decisions/017-fixture-response-handling.md) model delegated credential rotation, protected cursor state, exact receipt correlation and case updates without authenticating to Microsoft.

## Representative pilot fixtures

See [pilot fixture procedures](docs/PILOT_FIXTURES.md) for the three fictional adapter families and dry-run plan review. They are not real broker entries or live opt-out procedures.

## Local fixture release candidate

See [local release packaging and update runbook](docs/RELEASE.md), [recovery](docs/OPS_RECOVERY.md), and [API/CLI/MCP](docs/API.md). The candidate is for synthetic testing only. It is not a real-broker removal service. Apache-2.0 is approved; publication is not.

## Contributing and security

See [CONTRIBUTING.md](CONTRIBUTING.md), the [runnable fixture adapter example](docs/ADAPTERS.md), [security reporting](SECURITY.md) and [public-readiness gates](docs/PUBLIC_READINESS.md). Reports must use fictional fixtures and be reviewed for privacy before sharing. No private credentials, actual profiles, logs or original records in issues, PRs or CI.

Run `scripts/check-ci.sh build` for the local CI-equivalent build/unit/format/audit and supplemental privacy scan. The isolated integration and package gates are described in [Testing](docs/TESTING.md). Hosted CI has not run yet; no upload or publishing workflow is included.

## Work item workflow

1. Review [docs/STATUS.md](docs/STATUS.md) and [AGENTS.md](AGENTS.md).
2. Implement one assigned work item, run its required checks and update the handoff.
3. Obtain human review before committing or starting the next item.
4. Use docs/ROADMAP.md to choose work in dependency order. Never ask an agent to implement the entire roadmap.

First prompt:
> Read AGENTS.md, docs/STATUS.md, and docs/work-items/001-foundation.md, then only the documents referenced by that work item. Implement item 001 only. Inspect the repository before changing it. Run the acceptance tests, report actual results and remaining blockers, and update STATUS.md to reflect reality. Do not commit, push, or start another item without my approval.

Subsequent prompt:
> Implement work item NNN from docs/work-items/. Follow AGENTS.md. Read its referenced requirements and dependencies, verify prior items are actually complete, and stay within scope. Report tests, decisions and remaining risks. Do not implement subsequent items or commit/push.

For a review session:
> Review the current diff against the assigned work item, AGENTS.md and the security/testing requirements. Look for defects, unnecessary abstraction, unsafe side effects, missing tests and scope creep. Report findings by severity with file references. Do not make changes unless asked.

## Document map
- docs/PROJECT.md: purpose, principles, boundaries
- docs/REQUIREMENTS.md: numbered product requirements
- docs/ARCHITECTURE.md: components, state, contracts and data ownership
- docs/SECURITY.md: trust boundaries and safe operation
- docs/TESTING.md: verification strategy and release gates
- docs/PERSISTENCE.md: local database, protected key files, migrations and isolated integration tests
- docs/API.md: local authenticated API and OpenAPI
- docs/DISCOVERY.md: reviewed registry and offline fixture pipeline
- docs/TEMPORAL.md: authenticated local Temporal, worker and isolated workflow tests
- docs/PILOT_FIXTURES.md: representative fictional adapter procedures and preview boundaries
- docs/ADAPTERS.md: runnable contributor fixture adapter guide
- docs/RELEASE.md: local package, install/update/rollback
- docs/PUBLIC_READINESS.md: actual release gates and outstanding decisions
- docs/THIRD_PARTY.md: dependency attribution review
- docs/ROADMAP.md: ordered task index and release gates
- docs/STATUS.md: the only rolling implementation handoff
- docs/decisions/: accepted choices and unresolved decisions
- docs/work-items/: narrowly bounded implementation briefs

There is no real identity information, broker credential, or production configuration in this package. Do not add any to Git.
