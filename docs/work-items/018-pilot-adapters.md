# 018 — Pilot Adapters

**Phase:** Core workflow  
**Dependencies:** [007](./007-adapter-contract.md); [009](./009-discovery-orchestration.md); [011](./011-policy.md); [016](./016-outlook-provider.md); [017](./017-response-handling.md)  
**Requirements:** R03 R04 R06 R08 R20 R28

## Read before implementation
- [Engineering instructions](../../AGENTS.md)
- [Current implementation handoff](../STATUS.md)
- [Requirements](../REQUIREMENTS.md) — focus on IDs above
- [Architecture](../ARCHITECTURE.md) — relevant component/state sections only
- [Security](../SECURITY.md) and [Testing](../TESTING.md) — relevant controls and gates
- [Accepted/proposed decisions](../decisions/001-design-baseline.md)

## Objective
Validate representative official-channel adapters.

## In scope
Select a small number of documented brokers with supported official opt-out/email channels after reviewing published procedures; implement isolated adapters and fictional fixtures; dry-run planned request and expected response.

## Acceptance criteria and required tests
Registry provenance and capability reviewed; contract tests pass; generated request minimal and accurate; unsupported/changed flow safely queues action.

## Out of scope / constraints
No actual communication until explicit operator pilot approval; document selection. Do not implement later items. Use synthetic fixtures, not actual personal data. Real external effects require separate operator authorization.

## Definition of done
- Dependencies inspected and satisfied; no speculative future work.
- Implement item with small cohesive diff and documented material decisions.
- Run build, relevant tests and regression checks; record exact commands/results, including unverified criteria.
- Review diff for unnecessary abstraction, privacy leakage, unsafe side effects and scope creep.
- Update STATUS.md with actual results, blockers and next ready item; stop for human review.
