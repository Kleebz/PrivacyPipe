# 011 — Policy

**Phase:** Core workflow  
**Dependencies:** [005](./005-auth-api.md); [006](./006-broker-registry.md); [010](./010-case-attempt.md)  
**Requirements:** R06 R08 R09 R10 R18 R25

## Read before implementation
- [Engineering instructions](../../AGENTS.md)
- [Current implementation handoff](../STATUS.md)
- [Requirements](../REQUIREMENTS.md) — focus on IDs above
- [Architecture](../ARCHITECTURE.md) — relevant component/state sections only
- [Security](../SECURITY.md) and [Testing](../TESTING.md) — relevant controls and gates
- [Accepted/proposed decisions](../decisions/001-design-baseline.md)

## Objective
Centralize outbound eligibility and contact discipline.

## In scope
Implement channel approval, auth & profile revocation, strong-match or approved inquiry basis, dry-run, organization/global limits, cooldown, acknowledged deadline, max reminders, stop/pause transitions, sensitive disclosure approval; injectable clock and auditable reason codes.

## Acceptance criteria and required tests
Boundary tests for 14-day proposal, broker overrides, max reminders, concurrent limits, pause and stale evidence; revocation blocks queued actions; forbidden channel fails closed.

## Out of scope / constraints
Consult current broker instructions before live activation. Do not implement later items. Use synthetic fixtures, not actual personal data. Real external effects require separate operator authorization.

## Definition of done
- Dependencies inspected and satisfied; no speculative future work.
- Implement item with small cohesive diff and documented material decisions.
- Run build, relevant tests and regression checks; record exact commands/results, including unverified criteria.
- Review diff for unnecessary abstraction, privacy leakage, unsafe side effects and scope creep.
- Update STATUS.md with actual results, blockers and next ready item; stop for human review.
