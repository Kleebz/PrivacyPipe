# 005 — Auth Api

**Phase:** Identity  
**Dependencies:** [003](./003-profile-domain.md); [004](./004-protected-storage.md)  
**Requirements:** R01 R22 R25 R30

## Read before implementation
- [Engineering instructions](../../AGENTS.md)
- [Current implementation handoff](../STATUS.md)
- [Requirements](../REQUIREMENTS.md) — focus on IDs above
- [Architecture](../ARCHITECTURE.md) — relevant component/state sections only
- [Security](../SECURITY.md) and [Testing](../TESTING.md) — relevant controls and gates
- [Accepted/proposed decisions](../decisions/001-design-baseline.md)

## Objective
Private API and operator authorization.

## In scope
Create ASP.NET Core API, authenticated operator and service identity boundaries; local-only defaults; profile endpoints and OpenAPI; consistent errors and scoped operations.

## Acceptance criteria and required tests
Unauthenticated/unauthorized requests fail; revocation and profile scope validated; no credentials in OpenAPI; dry-run remains enforced.

## Out of scope / constraints
Choose minimal supported auth method and document trust model. Do not implement later items. Use synthetic fixtures, not actual personal data. Real external effects require separate operator authorization.

## Definition of done
- Dependencies inspected and satisfied; no speculative future work.
- Implement item with small cohesive diff and documented material decisions.
- Run build, relevant tests and regression checks; record exact commands/results, including unverified criteria.
- Review diff for unnecessary abstraction, privacy leakage, unsafe side effects and scope creep.
- Update STATUS.md with actual results, blockers and next ready item; stop for human review.
