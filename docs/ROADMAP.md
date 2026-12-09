# Roadmap

Run one work item at a time. IDs are the recommended linear order; listed dependencies show necessary prerequisites. No parallel agent coding on overlapping code without explicit maintainer coordination. A dependency is complete only after review and evidence. The project is planning-only at baseline.

| ID | Phase | Objective | Requires |
|---|---|---|---|
| [001](work-items/001-foundation.md) | Foundation | Establish a minimal buildable C# solution and engineering conventions. | — |
| [002](work-items/002-persistence.md) | Foundation | Establish PostgreSQL persistence skeleton. | 001 |
| [003](work-items/003-profile-domain.md) | Identity | Model authorized identity profiles. | 001 002 |
| [004](work-items/004-protected-storage.md) | Identity | Protect identifiers and evidence before using them externally. | 003 |
| [005](work-items/005-auth-api.md) | Identity | Private API and operator authorization. | 003 004 |
| [006](work-items/006-broker-registry.md) | Discovery | Create typed broker organization/site registry. | 002 005 |
| [007](work-items/007-adapter-contract.md) | Discovery | Create small C# adapter contract and fixture adapter. | 006 |
| [008](work-items/008-matching.md) | Discovery | Deterministic evidence-based identity resolution. | 003 004 007 |
| [009](work-items/009-discovery-orchestration.md) | Discovery | Build scoped read-only discovery pipeline. | 006 007 008 |
| [010](work-items/010-case-attempt.md) | Core workflow | Persist case and removal-attempt lifecycle. | 002 009 |
| [011](work-items/011-policy.md) | Core workflow | Centralize outbound eligibility and contact discipline. | 005 006 010 |
| [012](work-items/012-outbox.md) | Core workflow | Implement durable outbound action intent and uncertainty handling. | 010 011 |
| [013](work-items/013-temporal-host.md) | Core workflow | Stand up self-hosted Temporal and standard worker. | 002 005 |
| [014](work-items/014-removal-workflow.md) | Core workflow | Orchestrate attempt with durable waiting. | 010 011 012 013 |
| [015](work-items/015-email-port.md) | Core workflow | Define email provider seam and fake mailbox. | 012 014 |
| [016](work-items/016-outlook-provider.md) | Core workflow | Implement supported Outlook delegated OAuth and mail provider. | 004 005 015 |
| [017](work-items/017-response-handling.md) | Core workflow | Correlate and interpret known replies deterministically. | 014 015 |
| [018](work-items/018-pilot-adapters.md) | Core workflow | Validate representative official-channel adapters. | 007 009 011 016 017 |
| [019](work-items/019-pilot-gate.md) | Core workflow | Exercise complete core engine and obtain operator-approved pilot readiness. | 014 016 017 018 |
| [020](work-items/020-monitoring.md) | Adaptive monitoring | Adaptive read-only rescan scheduling. | 014 019 |
| [021](work-items/021-recurrence.md) | Adaptive monitoring | Track verified recurrence and escalation. | 020 |
| [022](work-items/022-pending-actions.md) | Exceptions | Human action queue and approvals. | 005 014 017 |
| [023](work-items/023-browser-worker.md) | Exceptions | Optional permitted browser task worker. | 013 011 022 |
| [024](work-items/024-paperwork.md) | Exceptions | Prepare paperwork without unintended disclosures. | 022 |
| [025](work-items/025-agent-contract.md) | Exceptions | Add optional budgeted agent analysis boundary. | 022 |
| [026](work-items/026-codex-provider.md) | Exceptions | Integrate Codex as first optional provider. | 025 |
| [027](work-items/027-maintenance-report.md) | Maintenance | Detect and consolidate adapter failures. | 007 017 023 025 |
| [028](work-items/028-notifications.md) | Maintenance | Daily actions and weekly summaries. | 021 022 |
| [029](work-items/029-retention.md) | Maintenance | Retention, export and profile purge. | 004 010 022 024 |
| [030](work-items/030-ops-recovery.md) | Maintenance | End-to-end restart, backup and restore. | 013 019 029 |
| [031](work-items/031-dashboard.md) | Clients | Svelte dashboard first usable slice. | 005 021 022 027 028 |
| [032](work-items/032-dashboard-actions.md) | Clients | Complete operational UI controls. | 029 030 031 |
| [033](work-items/033-cli.md) | Clients | Thin CLI for operators and future agents. | 005 030 |
| [034](work-items/034-mcp.md) | Clients | Expose narrow MCP tools. | 005 025 030 033 |
| [035](work-items/035-release.md) | Release | Package versioned install and controlled updates. | 019 027 030 032 034 |
| [036](work-items/036-public-readiness.md) | Release | Prepare community release with quality gates. | 028 029 035 |

## Milestone gates
- **001–019: Core engine** — deterministic end-to-end synthetic workflow, safe Outlook integration and operator-approved limited real pilot when ready. Security and policy before real sends. No-record is a valid completion. If live pilot is not authorized, mark it unverified rather than claiming success.
- **020–030: Intelligent automation and resilience** — recurring monitoring, human queue, optional browser and Codex analysis, maintenance reports, notifications, retention, recovery. No runtime code modifications.
- **031–036: Public release** — Svelte, CLI/MCP, versioned install and controlled release. Public distribution and licensing require owner approval.

Each session uses the README prompt and task brief. Status file is the handoff, not a transcript. If a task grows beyond a reasonable unit, split it into reviewed child tasks with explicit acceptance criteria and update this roadmap rather than expanding the session indefinitely.
