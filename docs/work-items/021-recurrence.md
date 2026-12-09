# 021 — Recurrence

**Phase:** Adaptive monitoring  
**Dependencies:** [020](./020-monitoring.md)  
**Requirements:** R11 R14 R15

## Read before implementation
- [Engineering instructions](../../AGENTS.md)
- [Current implementation handoff](../STATUS.md)
- [Requirements](../REQUIREMENTS.md) — focus on IDs above
- [Architecture](../ARCHITECTURE.md) — relevant component/state sections only
- [Security](../SECURITY.md) and [Testing](../TESTING.md) — relevant controls and gates
- [Accepted/proposed decisions](../decisions/001-design-baseline.md)

## Objective
Track verified recurrence and escalation.

## In scope
First recurrence 14-day monitoring, second flag and 7-day frequency, third escalation; configurable thresholds; create new attempt only on credible fresh evidence and eligibility; evidence pointers and repeat-offender view.

## Acceptance criteria and required tests
Duplicate observations don't increment; no evidence of prior absence means not confirmed recurrence; three genuine incidents correctly flagged; no extra contact solely due to flag.

## Out of scope / constraints
No automatic regulatory submission; no allegation of wrongdoing. Do not implement later items. Use synthetic fixtures, not actual personal data. Real external effects require separate operator authorization.

## Definition of done
- Dependencies inspected and satisfied; no speculative future work.
- Implement item with small cohesive diff and documented material decisions.
- Run build, relevant tests and regression checks; record exact commands/results, including unverified criteria.
- Review diff for unnecessary abstraction, privacy leakage, unsafe side effects and scope creep.
- Update STATUS.md with actual results, blockers and next ready item; stop for human review.
