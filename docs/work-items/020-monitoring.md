# 020 — Monitoring

**Phase:** Adaptive monitoring  
**Dependencies:** [014](./014-removal-workflow.md); [019](./019-pilot-gate.md)  
**Requirements:** R11 R13 R14

## Read before implementation
- [Engineering instructions](../../AGENTS.md)
- [Current implementation handoff](../STATUS.md)
- [Requirements](../REQUIREMENTS.md) — focus on IDs above
- [Architecture](../ARCHITECTURE.md) — relevant component/state sections only
- [Security](../SECURITY.md) and [Testing](../TESTING.md) — relevant controls and gates
- [Accepted/proposed decisions](../decisions/001-design-baseline.md)

## Objective
Adaptive read-only rescan scheduling.

## In scope
Persist next scan, jitter, prior outcomes, 30/14/7/60–90 day rules; incorporate published limits and pause; reuse case on pending attempt; verify freshness before recurrence.

## Acceptance criteria and required tests
Virtual clock tests for each interval, caps, jitter and simultaneous pending scans; unavailable does not count as absent; stale evidence cannot reopen.

## Out of scope / constraints
No periodic direct inquiries merely because scan due. Do not implement later items. Use synthetic fixtures, not actual personal data. Real external effects require separate operator authorization.

## Definition of done
- Dependencies inspected and satisfied; no speculative future work.
- Implement item with small cohesive diff and documented material decisions.
- Run build, relevant tests and regression checks; record exact commands/results, including unverified criteria.
- Review diff for unnecessary abstraction, privacy leakage, unsafe side effects and scope creep.
- Update STATUS.md with actual results, blockers and next ready item; stop for human review.
