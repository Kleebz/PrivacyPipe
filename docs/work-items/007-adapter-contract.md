# 007 — Adapter Contract

**Phase:** Discovery  
**Dependencies:** [006](./006-broker-registry.md)  
**Requirements:** R03 R04 R20 R28

## Read before implementation
- [Engineering instructions](../../AGENTS.md)
- [Current implementation handoff](../STATUS.md)
- [Requirements](../REQUIREMENTS.md) — focus on IDs above
- [Architecture](../ARCHITECTURE.md) — relevant component/state sections only
- [Security](../SECURITY.md) and [Testing](../TESTING.md) — relevant controls and gates
- [Accepted/proposed decisions](../decisions/001-design-baseline.md)

## Objective
Create small C# adapter contract and fixture adapter.

## In scope
Define typed capability, observation and request planning results, unsupported and error categories; isolated fake adapter and reusable contract tests; registry resolves configured adapter version.

## Acceptance criteria and required tests
New adapter requires no core edits beyond registration; unsupported operations typed; no adapter can bypass central dispatch; fixture tests require no network.

## Out of scope / constraints
No reflection plugin loader or universal scraping framework. Do not implement later items. Use synthetic fixtures, not actual personal data. Real external effects require separate operator authorization.

## Definition of done
- Dependencies inspected and satisfied; no speculative future work.
- Implement item with small cohesive diff and documented material decisions.
- Run build, relevant tests and regression checks; record exact commands/results, including unverified criteria.
- Review diff for unnecessary abstraction, privacy leakage, unsafe side effects and scope creep.
- Update STATUS.md with actual results, blockers and next ready item; stop for human review.
