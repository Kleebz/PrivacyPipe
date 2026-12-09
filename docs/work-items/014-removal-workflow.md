# 014 — Removal Workflow

**Phase:** Core workflow  
**Dependencies:** [010](./010-case-attempt.md); [011](./011-policy.md); [012](./012-outbox.md); [013](./013-temporal-host.md)  
**Requirements:** R08 R09 R10 R11 R12 R16 R31

## Read before implementation
- [Engineering instructions](../../AGENTS.md)
- [Current implementation handoff](../STATUS.md)
- [Requirements](../REQUIREMENTS.md) — focus on IDs above
- [Architecture](../ARCHITECTURE.md) — relevant component/state sections only
- [Security](../SECURITY.md) and [Testing](../TESTING.md) — relevant controls and gates
- [Accepted/proposed decisions](../decisions/001-design-baseline.md)

## Objective
Orchestrate attempt with durable waiting.

## In scope
Start/reconcile stable attempt workflow ID, execute policy/preparation/outbox activities, durable timers, response signals and pending action signals; handle cancellation and duplicate signals; persist outcome to DB.

## Acceptance criteria and required tests
Virtual-time tests cover response before/after wait, deadlines, no record, retries, revoke, restart and unknown send; no raw identifiers in history.

## Out of scope / constraints
No live channel or actual email. Do not implement later items. Use synthetic fixtures, not actual personal data. Real external effects require separate operator authorization.

## Definition of done
- Dependencies inspected and satisfied; no speculative future work.
- Implement item with small cohesive diff and documented material decisions.
- Run build, relevant tests and regression checks; record exact commands/results, including unverified criteria.
- Review diff for unnecessary abstraction, privacy leakage, unsafe side effects and scope creep.
- Update STATUS.md with actual results, blockers and next ready item; stop for human review.
