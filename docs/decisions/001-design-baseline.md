# Design decisions — discussion baseline

Accepted: C#/.NET; Svelte; Temporal self-hosted; separate worker categories; dedicated Outlook mailbox; multiple authorized profiles; API-first approach with MCP/CLI; PostgreSQL proposed in diagram and accepted deployment direction; Docker Compose; modular C# broker adapters; deterministic first; optional Codex initial provider; adapters for future agent providers; human-controlled maintenance; daily action/weekly status reports; adaptive read-only scans; repeat recurrence flagging; history retention with raw data minimization; approval before updates; isolated testing.

Accepted values: 30-day default scan, 14-day post-removal verification, 7–14-day repeat recurrence, 60–90-day no-record interval; raw observations 90 days, debug logs 30 days, indefinite minimized history by default. Values adjustable and subordinate to broker instructions. No duplicate concurrent case attempts. New verified recurrence creates a legitimate subsequent attempt.

Economic constraint: owner should not incur required hosting/service/token cost for the public project; users bring own infrastructure/mailbox and optional paid agent tools. Core should still run without agent. Verify actual hosting/provider limits before relying on a specific service.

Accepted license: Apache-2.0 (operator approved during item 036).

Proposals to review when relevant: precise match thresholds and corroboration rules based on synthetic/verified examples; 14-day reminder interval and two reminders max; exact package layout, auth solution, key management, browser/agent isolation, provider capabilities; notification delivery initially email; public container registry and release platform subject to current terms. Escalation drafts are reviewed/submitted by human. No jurisdiction-specific legal claims without fresh verification.

Open implementation decisions: authorized pilot brokers; retention duration of screenshots and backups; consent/revocation UX; mailbox reauthorization flow; provider budget metric (provider usage may be unavailable); worker network setup; restore policy for deleted profiles. Resolve at relevant item, documenting design rationale in a short ADR if material. Do not make these all blockers for foundation.


## Foundation decisions

- Project name: **PrivacyPipe** (including .NET assembly names). The owner approved this rename after Foundation implementation; use `privacy-pipe` for the directory and intended repository slug. The extracted planning package is now at the project root; the local Git repository starts on `main` with no commits or remote. Publication and license selection remain separate decisions.
- Use .NET 10 LTS with the exact stable SDK 10.0.405 (runtime 10.0.16), verified against the [official release metadata](https://builds.dotnet.microsoft.com/dotnet/release-metadata/10.0/releases.json). Disable SDK roll-forward for lock-file reproducibility; keep it current through intentional reviewed patch updates. See the [SDK/lock-file guidance](https://learn.microsoft.com/dotnet/core/install/upgrade).
- Start with `PrivacyPipe.Application` and `PrivacyPipe.Application.Tests` only. The product identity smoke tests validate the application assembly and its name without adding domain rules. Add the domain and other projects only when they contain actual functionality.
- Use MSTest.TestFramework and MSTest.TestAdapter 4.5.3 with Microsoft.NET.Test.Sdk 18.12.0 for ordinary deterministic unit tests discoverable by `dotnet test`. These are test-only dependencies; exact versions and generated transitive lock files are reviewed in version control. Restore uses the public NuGet source only. No application dependency, infrastructure, credentials, AI, or live fixtures.
- The solution uses the SDK-supported SLNX format; shared project settings enforce nullable references, warning-free builds and lock-file generation. Formatting conventions are in .editorconfig.
