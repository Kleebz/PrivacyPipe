# 025 — Agent Contract

**Phase:** Exceptions  
**Dependencies:** [022](./022-pending-actions.md)  
**Requirements:** R05 R19 R25 R30

## Read before implementation
- [Engineering instructions](../../AGENTS.md)
- [Current implementation handoff](../STATUS.md)
- [Requirements](../REQUIREMENTS.md) — focus on IDs above
- [Architecture](../ARCHITECTURE.md) — relevant component/state sections only
- [Security](../SECURITY.md) and [Testing](../TESTING.md) — relevant controls and gates
- [Accepted/proposed decisions](../decisions/001-design-baseline.md)

## Objective
Add optional budgeted agent analysis boundary.

## In scope
Provider capabilities and typed input/output; redacted evidence, allowed analysis tasks and restricted permissions; reserve per-profile/global usage caps, time/call/output bounds; fake provider; disabled mode.

## Acceptance criteria and required tests
Disabled/no agent leaves deterministic execution working; budget exhaustion queues action; malformed or hostile output rejected; no side effects or raw credentials.

## Out of scope / constraints
No generic autonomous agent/browser control. Do not implement later items. Use synthetic fixtures, not actual personal data. Real external effects require separate operator authorization.

## Definition of done
- Dependencies inspected and satisfied; no speculative future work.
- Implement item with small cohesive diff and documented material decisions.
- Run build, relevant tests and regression checks; record exact commands/results, including unverified criteria.
- Review diff for unnecessary abstraction, privacy leakage, unsafe side effects and scope creep.
- Update STATUS.md with actual results, blockers and next ready item; stop for human review.
