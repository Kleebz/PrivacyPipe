# 019 — Pilot Gate

**Phase:** Core workflow  
**Dependencies:** [014](./014-removal-workflow.md); [016](./016-outlook-provider.md); [017](./017-response-handling.md); [018](./018-pilot-adapters.md)  
**Requirements:** R08 R09 R12 R16 R28 R31

## Read before implementation
- [Engineering instructions](../../AGENTS.md)
- [Current implementation handoff](../STATUS.md)
- [Requirements](../REQUIREMENTS.md) — focus on IDs above
- [Architecture](../ARCHITECTURE.md) — relevant component/state sections only
- [Security](../SECURITY.md) and [Testing](../TESTING.md) — relevant controls and gates
- [Accepted/proposed decisions](../decisions/001-design-baseline.md)

## Objective
Exercise complete core engine and obtain operator-approved pilot readiness.

## In scope
Fake end-to-end discovery-to-close with restart and duplicate signals; review planned real destinations/payloads; give operator a limited live activation plan; record actual outcome only if separately authorized.

## Acceptance criteria and required tests
Fake removal and no-record flows, unknown send and duplicate tests pass; restart recovery demonstrated; live gate off by default; report actual vs unverified results.

## Out of scope / constraints
No bulk outreach or automatic pilot activation. Do not implement later items. Use synthetic fixtures, not actual personal data. Real external effects require separate operator authorization.

## Definition of done
- Dependencies inspected and satisfied; no speculative future work.
- Implement item with small cohesive diff and documented material decisions.
- Run build, relevant tests and regression checks; record exact commands/results, including unverified criteria.
- Review diff for unnecessary abstraction, privacy leakage, unsafe side effects and scope creep.
- Update STATUS.md with actual results, blockers and next ready item; stop for human review.
