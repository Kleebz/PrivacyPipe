# PrivacyPipe

**PrivacyPipe — the open-source personal data removal pipeline.**

PrivacyPipe is a planned self-hosted privacy automation application for authorized personal data removal. It is intended for open-source distribution, with licensing and publication still awaiting approval. The current implementation is the C# foundation and local PostgreSQL persistence skeleton; no identity data processing or broker communication exists yet.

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

The application library has no package dependencies. Persistence uses EF Core 10 and the Npgsql PostgreSQL provider. All projects track NuGet lock files with exact direct package versions. The EF migration CLI is pinned in the local .NET tool manifest. Update the SDK and dependencies deliberately, review the changes and vulnerability advisories, regenerate lock files with `dotnet restore PrivacyPipe.slnx --force-evaluate`, then rerun the checks above. Do not add private package feeds or credentials to repository configuration.

Keep local configuration, credentials, keys, profile data, evidence, backups and diagnostics outside the repository. The ignore rules are defense in depth, not a substitute for reviewing files and diffs before staging or publishing. Use fictional fixtures only. Review and approve the initial repository contents and license before public release.

## PostgreSQL development and integration tests

See [Persistence development](docs/PERSISTENCE.md) for local Compose setup, secret files, migrations and recovery. For the isolated integration suite, after the Release build and obtaining the pinned PostgreSQL image, run:

```sh
scripts/test-persistence.sh
```

The harness starts a distinct database and application role in a unique disposable Docker Compose project, with generated synthetic credentials, a loopback-only random port, and an independent volume. It tests migration, role restrictions, connection failure, and restart, then removes only its own test resources. It never uses the development database.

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
- docs/PERSISTENCE.md: local database, migrations and isolated integration tests
- docs/ROADMAP.md: ordered task index and release gates
- docs/STATUS.md: the only rolling implementation handoff
- docs/decisions/: accepted choices and unresolved decisions
- docs/work-items/: narrowly bounded implementation briefs

There is no real identity information, broker credential, or production configuration in this package. Do not add any to Git.
