# Architecture

## Proposed layout (adjust only with documented rationale)
```
src/
  PrivacyPipe.Domain/          # Entities, policies, value types
  PrivacyPipe.Application/     # Use cases, ports, authorization, orchestration interfaces
  PrivacyPipe.Infrastructure/  # PostgreSQL, encryption, external provider implementations
  PrivacyPipe.Api/             # ASP.NET Core API / OpenAPI
  PrivacyPipe.Workflows/       # Temporal definitions and shared activity contracts
  PrivacyPipe.Worker/          # Standard activity host
  PrivacyPipe.Brokers/         # Typed broker adapters, grouped by stable broker ID
  PrivacyPipe.BrowserWorker/   # Optional permitted Playwright tasks
  PrivacyPipe.AgentWorker/     # Optional restricted provider runner
  PrivacyPipe.Mcp/             # Thin read-only stdio MCP adapter over API
  PrivacyPipe.Cli/             # Thin authenticated operator CLI
  web/                     # Svelte
tests/                     # Corresponding focused test projects, fictional fixtures
deploy/                    # Compose, documented worker configuration
docs/
```
Start with the minimum projects used by each item. Do not pre-create empty projects or adopt separate services purely for folder symmetry. Backend can be modular monolith with worker executables. Use a supported .NET LTS, supported SDKs and a pinned Svelte toolchain; verify official docs when implementing.

## Boundaries
API is the application entry point for operator, dashboard, CLI and MCP. Application policies own authorization, matching and contact decisions; adapters describe supported official actions, never send independently. PostgreSQL is authoritative for cases, attempt uniqueness, evidence metadata, outbox, audit and policy. Temporal owns execution progress, timers and task routing, not independent business truth. Keep separate databases/users for Temporal persistence and app data.

```mermaid
flowchart TD
  UI[Svelte / CLI / MCP] --> API[ASP.NET Core API]
  API --> App[Application policies]
  App --> DB[(PostgreSQL)]
  App --> T[Temporal]
  T --> W[Standard worker]
  T --> B[Optional browser worker]
  T --> A[Optional agent worker]
  W --> P[Approved external actions]
  B --> P
  A --> Review[Bounded assistance / review]
  P --> App
```

## Proposed data model
- Profile: opaque ID, authorization status, purpose, encrypted identifying fields and lifecycle timestamps. Revocation immediately blocks pending work.
- BrokerOrganization: canonical ID, aliases/owned sites (verified relationships), contact limits and policies. BrokerSite: organization ID, URL and approved capabilities, provenance, adapter key/version.
- DiscoveryObservation: profile/site IDs, source reference/time/freshness, normalized comparison result, minimal protected evidence pointer; never store unrelated records.
- Case: unique (profileId, canonicalBrokerOrganizationId), first/last seen, latest confirmed absence, monitoring due date; persistent history.
- Attempt: case ID, generation, status, start/end timestamps, trigger, outcome and provider evidence. Database enforces at most one non-terminal attempt per case (e.g. partial unique index); also unique generation per case. All mutations transactional, concurrency-aware.
- OutboundAction: attempt ID, channel, purpose, logical idempotency key, policy decision, payload reference, submission state, provider correlation, uncertainty marker. Persistent audit and outbox.
- IncomingMessage: provider message ID, thread reference, deduplication key, verified correlation status, parsed outcome, evidence pointer.
- PendingAction: opaque ID, category, allowed operation, due date, state, approver/decision, expires at. No credentials in record.
- Evidence: encrypted object/payload, minimal metadata, hash, retention category, access audit. Retain minimized derived facts after raw expiry.
- ScanSchedule / Incident / MaintenanceIssue: due time, recurrence count, grouping fingerprint, version, severity, observed result.
- WorkerStatus and AgentBudget: capability, last heartbeat or task status, budget reservations, actual usage where available; no secrets.
DB migrations and actual column designs are introduced per task; this is a conceptual model, not a forced ORM schema.

## Lifecycle and invariants
Case survives attempt closure. An attempt goes Created -> PolicyChecked -> Prepared -> Submitting -> AwaitingResponse -> [AwaitingAction or FollowUpDue] -> terminal outcome. Submitting may go to DeliveryUnknown, where reconciliation or human review is needed before retry. A policy denial or revoked profile blocks external actions. Terminal outcomes include Removed, Suppressed, NoRecord, Refused, Unresolved, Cancelled; verification is a separate evidence state (not checked / observed absent / observed present / inaccessible). A workflow may finish successfully with NoRecord; do not increment deletion counts.

A fresh observation while an attempt is open attaches to existing case. Fresh credible observation after confirmed absence can start next generation if policy agrees; compare timestamps, source/cache freshness and record identity. Ambiguous observations cannot prove republication. No action merely because a timer fires; recheck profile authorization, organization state, deadline, limits, idempotency and dry-run before dispatch. Follow-ups attach to existing attempt. Repeated identical events must not create a new attempt.

## Durable external effects
Workflow IDs derived from opaque case/attempt IDs. Stable logical action keys per attempt/purpose; unique DB constraints and transactional state change/outbox. Activity retries are at-least-once: external providers may not support idempotency. Reserve dispatch before send; if crash/timeout could have sent, mark unknown, reconcile supported provider evidence, never blind resend. Do not claim exactly-once email. Reconcile DB-to-Temporal starts/signals after crash; duplicate signals safe. Workflow definitions deterministic, I/O only in activities, timer-based wait, version-compatible workflow updates. Keep private payloads outside workflow history, signals, search attributes and activity errors; pass IDs and minimal statuses.

## Worker topology
N150/16GB is initial target to measure, not a guaranteed capacity. Compose runs core services on server; workers may run on server, desktop or small Linux host if supported and resources sufficient. Separate queues for standard, browser and AI tasks; capability registration and bounded concurrency. Browser work persists task intent, stage, URL (only safe metadata), opaque session reference and expiry; never promise restoration of arbitrary tabs after reboot. Headless automation where allowed, interactive browser tasks require explicit operator session. No browser/AI requirement on standard workers. Host services start at boot after storage is unlocked.

## Provider interfaces
Use focused interfaces when a second provider or test seam warrants it: email send/read, broker adapter capabilities and supported actions, protected evidence store, notification delivery, bounded agent analysis. Define typed results: supported/unsupported, observation, prepared request, action-required, retryable failure, permanent failure, unknown delivery. Adapter outputs plans/observations, application policy authorizes real effects. Agents propose structured analysis/actions, not authority to send or execute arbitrary commands. Validate schemas and policy; reject unexpected output. Provider capabilities and timeouts must be explicit.

## Ops
Server-side API auth is mandatory even on LAN; no public binding by default. Separate worker credentials, no direct database access for UI/agent, authenticated private worker connection, encrypted storage and backup. Configure secrets outside Git. Core operation does not require external AI or paid services. Updates are versioned, manual approval, tested migration and rollback/restore plan. 
