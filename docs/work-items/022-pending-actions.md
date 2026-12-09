# 022 — Pending Actions

**Phase:** Exceptions  
**Dependencies:** [005](./005-auth-api.md); [014](./014-removal-workflow.md); [017](./017-response-handling.md)  
**Requirements:** R08 R18 R23 R25

## Read before implementation
- [Engineering instructions](../../AGENTS.md)
- [Current implementation handoff](../STATUS.md)
- [Requirements](../REQUIREMENTS.md) — focus on IDs above
- [Architecture](../ARCHITECTURE.md) — relevant component/state sections only
- [Security](../SECURITY.md) and [Testing](../TESTING.md) — relevant controls and gates
- [Accepted/proposed decisions](../decisions/001-design-baseline.md)

## Objective
Human action queue and approvals.

## In scope
Define typed pending categories, assignment, expiry, evidence access and review/resolve endpoints; explicit approval for sensitive documents per destination; resume workflow by signal and recheck authorization.

## Acceptance criteria and required tests
Expired/duplicate approval fails safely; revoke blocks resume; no sensitive data in approval notifications; one blocked case doesn't block others.

## Out of scope / constraints
No document upload/transmission until approved. Do not implement later items. Use synthetic fixtures, not actual personal data. Real external effects require separate operator authorization.

## Definition of done
- Dependencies inspected and satisfied; no speculative future work.
- Implement item with small cohesive diff and documented material decisions.
- Run build, relevant tests and regression checks; record exact commands/results, including unverified criteria.
- Review diff for unnecessary abstraction, privacy leakage, unsafe side effects and scope creep.
- Update STATUS.md with actual results, blockers and next ready item; stop for human review.
