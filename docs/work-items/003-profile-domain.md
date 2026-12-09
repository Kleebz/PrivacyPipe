# 003 — Profile Domain

**Phase:** Identity  
**Dependencies:** [001](./001-foundation.md); [002](./002-persistence.md)  
**Requirements:** R01 R02 R25 R26

## Read before implementation
- [Engineering instructions](../../AGENTS.md)
- [Current implementation handoff](../STATUS.md)
- [Requirements](../REQUIREMENTS.md) — focus on IDs above
- [Architecture](../ARCHITECTURE.md) — relevant component/state sections only
- [Security](../SECURITY.md) and [Testing](../TESTING.md) — relevant controls and gates
- [Accepted/proposed decisions](../decisions/001-design-baseline.md)

## Objective
Model authorized identity profiles.

## In scope
Create profile identifier, authorization status and lifecycle with minimal fields; add persistence and profile CRUD/use cases; model historical addresses/aliases; validate revocation and ownership scope. Use fictional fixtures only.

## Acceptance criteria and required tests
Independent profiles do not cross-match; invalid fields rejected; revoked profile cannot be used; storage integration tests pass.

## Out of scope / constraints
Avoid collecting government IDs by default. Do not implement later items. Use synthetic fixtures, not actual personal data. Real external effects require separate operator authorization.

## Definition of done
- Dependencies inspected and satisfied; no speculative future work.
- Implement item with small cohesive diff and documented material decisions.
- Run build, relevant tests and regression checks; record exact commands/results, including unverified criteria.
- Review diff for unnecessary abstraction, privacy leakage, unsafe side effects and scope creep.
- Update STATUS.md with actual results, blockers and next ready item; stop for human review.
