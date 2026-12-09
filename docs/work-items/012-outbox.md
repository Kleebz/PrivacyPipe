# 012 — Outbox

**Phase:** Core workflow  
**Dependencies:** [010](./010-case-attempt.md); [011](./011-policy.md)  
**Requirements:** R09 R10 R31

## Read before implementation
- [Engineering instructions](../../AGENTS.md)
- [Current implementation handoff](../STATUS.md)
- [Requirements](../REQUIREMENTS.md) — focus on IDs above
- [Architecture](../ARCHITECTURE.md) — relevant component/state sections only
- [Security](../SECURITY.md) and [Testing](../TESTING.md) — relevant controls and gates
- [Accepted/proposed decisions](../decisions/001-design-baseline.md)

## Objective
Implement durable outbound action intent and uncertainty handling.

## In scope
Transactional outbox and logical action keys; reserve authorized dispatch, record provider evidence, classify unknown delivery; reconcile crash/timeout without blindly resending. Fake sender only.

## Acceptance criteria and required tests
Concurrent dispatch reserves once; restart after pre-send vs uncertain send handled; duplicate logical action blocked; dry-run never invokes sender; audit survives crash.

## Out of scope / constraints
No promise of exactly-once external messages. Do not implement later items. Use synthetic fixtures, not actual personal data. Real external effects require separate operator authorization.

## Definition of done
- Dependencies inspected and satisfied; no speculative future work.
- Implement item with small cohesive diff and documented material decisions.
- Run build, relevant tests and regression checks; record exact commands/results, including unverified criteria.
- Review diff for unnecessary abstraction, privacy leakage, unsafe side effects and scope creep.
- Update STATUS.md with actual results, blockers and next ready item; stop for human review.
