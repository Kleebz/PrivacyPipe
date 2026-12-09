# 006 — Broker Registry

**Phase:** Discovery  
**Dependencies:** [002](./002-persistence.md); [005](./005-auth-api.md)  
**Requirements:** R03 R20

## Read before implementation
- [Engineering instructions](../../AGENTS.md)
- [Current implementation handoff](../STATUS.md)
- [Requirements](../REQUIREMENTS.md) — focus on IDs above
- [Architecture](../ARCHITECTURE.md) — relevant component/state sections only
- [Security](../SECURITY.md) and [Testing](../TESTING.md) — relevant controls and gates
- [Accepted/proposed decisions](../decisions/001-design-baseline.md)

## Objective
Create typed broker organization/site registry.

## In scope
Stable keys, verified aliases, official channels, provenance, capability flags, policy metadata and version; reviewed import from public registries with no personal data; start with fictional test registry.

## Acceptance criteria and required tests
Import idempotent; aliases converge only with evidence; unknown channels disabled; malformed or duplicate inputs rejected.

## Out of scope / constraints
No real personal-data searches; no custom DSL. Do not implement later items. Use synthetic fixtures, not actual personal data. Real external effects require separate operator authorization.

## Definition of done
- Dependencies inspected and satisfied; no speculative future work.
- Implement item with small cohesive diff and documented material decisions.
- Run build, relevant tests and regression checks; record exact commands/results, including unverified criteria.
- Review diff for unnecessary abstraction, privacy leakage, unsafe side effects and scope creep.
- Update STATUS.md with actual results, blockers and next ready item; stop for human review.
