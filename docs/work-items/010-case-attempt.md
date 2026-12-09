# 010 — Case Attempt

**Phase:** Core workflow  
**Dependencies:** [002](./002-persistence.md); [009](./009-discovery-orchestration.md)  
**Requirements:** R09 R11 R12

## Read before implementation
- [Engineering instructions](../../AGENTS.md)
- [Current implementation handoff](../STATUS.md)
- [Requirements](../REQUIREMENTS.md) — focus on IDs above
- [Architecture](../ARCHITECTURE.md) — relevant component/state sections only
- [Security](../SECURITY.md) and [Testing](../TESTING.md) — relevant controls and gates
- [Accepted/proposed decisions](../decisions/001-design-baseline.md)

## Objective
Persist case and removal-attempt lifecycle.

## In scope
Define case unique profile/organization, attempt generation and transactional single-open constraint; state transitions, outcome vs verification distinction and history; attach observations to current attempt.

## Acceptance criteria and required tests
Concurrent discoveries yield one case/attempt; terminal no-record doesn't count as removal; invalid transitions rejected; history survives new generation and restart.

## Out of scope / constraints
No email sends or Temporal yet. Do not implement later items. Use synthetic fixtures, not actual personal data. Real external effects require separate operator authorization.

## Definition of done
- Dependencies inspected and satisfied; no speculative future work.
- Implement item with small cohesive diff and documented material decisions.
- Run build, relevant tests and regression checks; record exact commands/results, including unverified criteria.
- Review diff for unnecessary abstraction, privacy leakage, unsafe side effects and scope creep.
- Update STATUS.md with actual results, blockers and next ready item; stop for human review.
