# 015 — Email Port

**Phase:** Core workflow  
**Dependencies:** [012](./012-outbox.md); [014](./014-removal-workflow.md)  
**Requirements:** R07 R08 R28

## Read before implementation
- [Engineering instructions](../../AGENTS.md)
- [Current implementation handoff](../STATUS.md)
- [Requirements](../REQUIREMENTS.md) — focus on IDs above
- [Architecture](../ARCHITECTURE.md) — relevant component/state sections only
- [Security](../SECURITY.md) and [Testing](../TESTING.md) — relevant controls and gates
- [Accepted/proposed decisions](../decisions/001-design-baseline.md)

## Objective
Define email provider seam and fake mailbox.

## In scope
Typed send/read results, stable correlations, cursors and deduplication; in-memory or test durable fake, synthetic request templates with minimal disclosures; handle delivery unknown.

## Acceptance criteria and required tests
Full fake send/read cycle; duplicate provider message ignored; malformed results fail safely; no external calls.

## Out of scope / constraints
No Graph OAuth yet. Do not implement later items. Use synthetic fixtures, not actual personal data. Real external effects require separate operator authorization.

## Definition of done
- Dependencies inspected and satisfied; no speculative future work.
- Implement item with small cohesive diff and documented material decisions.
- Run build, relevant tests and regression checks; record exact commands/results, including unverified criteria.
- Review diff for unnecessary abstraction, privacy leakage, unsafe side effects and scope creep.
- Update STATUS.md with actual results, blockers and next ready item; stop for human review.
