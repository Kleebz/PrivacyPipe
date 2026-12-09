# 029 — Retention

**Phase:** Maintenance  
**Dependencies:** [004](./004-protected-storage.md); [010](./010-case-attempt.md); [022](./022-pending-actions.md); [024](./024-paperwork.md)  
**Requirements:** R26 R25 R31

## Read before implementation
- [Engineering instructions](../../AGENTS.md)
- [Current implementation handoff](../STATUS.md)
- [Requirements](../REQUIREMENTS.md) — focus on IDs above
- [Architecture](../ARCHITECTURE.md) — relevant component/state sections only
- [Security](../SECURITY.md) and [Testing](../TESTING.md) — relevant controls and gates
- [Accepted/proposed decisions](../decisions/001-design-baseline.md)

## Objective
Retention, export and profile purge.

## In scope
Implement policy by evidence class; 90-day raw data/30-day logs, configurable screenshots, delete temporary ID docs after purpose; preserve minimized history; export securely; cancel jobs and revoke on purge; backup deletion reconciliation documented.

## Acceptance criteria and required tests
Clock tests for expiry and holds; purge prevents pending dispatch and removes references/data; other profiles unaffected; test exports contain only authorized data.

## Out of scope / constraints
Backup expiration and restore tombstones explicitly addressed. Do not implement later items. Use synthetic fixtures, not actual personal data. Real external effects require separate operator authorization.

## Definition of done
- Dependencies inspected and satisfied; no speculative future work.
- Implement item with small cohesive diff and documented material decisions.
- Run build, relevant tests and regression checks; record exact commands/results, including unverified criteria.
- Review diff for unnecessary abstraction, privacy leakage, unsafe side effects and scope creep.
- Update STATUS.md with actual results, blockers and next ready item; stop for human review.
