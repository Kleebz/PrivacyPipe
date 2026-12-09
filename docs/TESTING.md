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
