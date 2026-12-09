# Product requirements

MUST denotes the agreed target unless explicitly marked proposed. Work items stage these; not every requirement belongs to the MVP.

| ID | Requirement |
|---|---|
| R01 | Support multiple identity profiles for the operator or explicitly authorized people; track authorization, revocation and profile scope. Single operator initially, not multi-tenant SaaS. |
| R02 | Store names, aliases, historical/current addresses, phone and email as needed. Collect minimally; sensitive identifiers and files optional and restricted. |
| R03 | Broker registry with stable IDs, organization grouping, official contact/opt-out channels, provenance, capabilities, applicable policies, last review and adapter version. Seed from reputable public registries and published directories, validate additions; no personal records in public registry. |
| R04 | Passive discovery via permitted official/public channels and active direct inquiries when justified. Never infer universal statutory rights. Unverified channels remain manual or disabled. |
| R05 | Deterministic identity matching first: normalized fields, corroboration, conflict checks, source freshness, evidence explanation. Model assistance optional for ambiguity, not sole authority; score is not calibrated probability unless validated. High-confidence own-profile matches eligible for automatic request under policy. |
| R06 | Support an authorized direct inquiry/deletion request even with no public record, when broker offers that option; distinguish this from a matched listing. Avoid disclosing unnecessary identity attributes. |
| R07 | Use dedicated Outlook mailbox initially via supported Microsoft Graph delegated OAuth; interchangeable email provider; handle reauthorization and revocation. Persist only needed mail metadata/content; correlate via reliable thread/request evidence. |
| R08 | Standard request preparation, send, response processing, and follow-up via approved channels; identity verification, paperwork and unusual conditions enter pending actions. Template must not assert unsupported law or invent identity evidence/signatures. |
| R09 | One open removal attempt per profile and canonical broker organization, across concurrent scans/workers. Deduplicate logical messages durably; never blindly resend after uncertain external delivery. |
| R10 | Central outbound policy: configurable broker/organization and global rates, minimum waits, acknowledged deadlines, max reminders, stop/refusal handling, quiet cooldown; honor broker requests and published channels. Proposed default: first reminder after 14 days then 14 days later, max two unless policy requires longer/no follow-up. |
| R11 | Durable per-broker/profile case and successive attempts. A new scan updates an open attempt; confirmed republication after prior closure may open a new attempt with freshness checks, not stale result churn. |
| R12 | Outcomes distinguish removal confirmed, opt-out confirmed, no record found, unresolved, refused, pending user action, and verification results. A no-record response completes an attempt successfully without counting as deletion. |
| R13 | Default read-only scan every 30 days; new brokers promptly; verification 14 days after confirmed removal; repeated republication 14/7 days; consistently absent 60–90 days. Jitter and caps; only permitted sources. Skip duplicate requests while pending. |
| R14 | Repeat recurrence tracking: first verified republication increases monitoring; second flags repeat offender, third flags escalation. Preserve evidence and prior confirmation. Counts and thresholds configurable. No assumption of malicious/illegal conduct; no extra email merely because flagged. |
| R15 | Prepare escalation evidence/complaint draft if warranted; human reviews and submits. Source attribution investigation is limited to documented provenance and lawful sources. |
| R16 | Temporal self-hosted orchestration, persisted across restart, wait for responses/manual action, independently deployed worker queues; use durable timers and signals. |
| R17 | C# standard worker, optional Playwright worker for permitted forms, optional AI worker for bounded exception assistance. Offline worker tasks remain pending; resume from durable task state, not a guaranteed live browser tab. |
| R18 | Detect CAPTCHA/access restriction, use official alternative channels when available, otherwise preserve eligible session securely and queue human action. Never bypass challenges. |
| R19 | Bring your own agent: Codex initially; provider contract for Claude Code, OpenCode, Hermes or others; capability checks, redacted data, budget/time/call limits, disable AI without affecting deterministic workloads. No central token bills. |
| R20 | Modular C# adapters and shared utilities with contract tests; no custom YAML/JSON workflow language. Typed metadata/configuration acceptable. |
| R21 | Consolidated maintenance reports containing failures, versions, suspected changes, sanitized evidence and optional suggestions; check available community fixes first. Human code review and release; no live code edits by runtime agents. |
| R22 | API-first ASP.NET Core, PostgreSQL, Svelte dashboard; optional CLI and MCP surface with same authorization and outbound policies; OpenAPI for developers. |
| R23 | Dashboard: discovery status, cases and attempts, outcomes, recurrence, worker state, pending actions, maintenance, audit and settings; differentiate verified vs claimed. |
| R24 | Daily pending-action digest and weekly status summary; urgent time-sensitive notifications only. Email initial provider, optional Telegram/ntfy later. No PII by default in notifications. |
| R25 | Encrypt sensitive records, documents and backups; segregate keys/credentials; least privilege; no raw private data in workflow histories, public reports or logs. Private network default (local/Tailscale). |
| R26 | Indefinite minimized history/removal confirmations/relevant correspondence by default; raw discovery 90 days, debug logs 30 days, screenshots configurable and verification documents purge after use by default. Export and purge profile with documented backup expiration. |
| R27 | Versioned Docker Compose distribution, independent workers, review-before-updates, rollback plan, no requirement for desktop sign-in after host storage unlocked. Operator handles firmware/power recovery and boot settings. |
| R28 | Dry-run, synthetic profiles, fixtures, mock email, virtual-time workflow testing, isolated CI; live pilot explicitly authorized separately. |
| R29 | Public repo and versioned public distribution; no centralized AI subscription or infrastructure cost to project owner. Users provide own optional agent access. Licensing decision before release. |
| R30 | Agent access: bounded read tools and approved operations; no arbitrary browser/shell/database tools or policy override. Default read-only; side effects go through same application service. |
| R31 | Recover across server restart and worker outage, track health, timeouts and reconciliation of uncertain side effects. Backup/restore tested. |
| R32 | Provide an easy documented install, contributor guide, adapter example, troubleshooting, privacy and reporting guidance, reproducible release process. |
