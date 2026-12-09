# 030 — Ops Recovery

**Phase:** Maintenance  
**Dependencies:** [013](./013-temporal-host.md); [019](./019-pilot-gate.md); [029](./029-retention.md)  
**Requirements:** R25 R27 R31

## Read before implementation
- [Engineering instructions](../../AGENTS.md)
- [Current implementation handoff](../STATUS.md)
- [Requirements](../REQUIREMENTS.md) — focus on IDs above
- [Architecture](../ARCHITECTURE.md) — relevant component/state sections only
- [Security](../SECURITY.md) and [Testing](../TESTING.md) — relevant controls and gates
- [Accepted/proposed decisions](../decisions/001-design-baseline.md)

## Objective
End-to-end restart, backup and restore.

## In scope
Private deployment, worker health/capability visibility, separately deployable workers, documented system boot and unavailable-worker behavior; encrypted backup and tested restore; pause/kill switch.

## Acceptance criteria and required tests
Simulated server and worker restart, encrypted restore, failed key access, purge reconciliation and pause verified; baseline resource measurements on available hardware, not invented.

## Out of scope / constraints
No automatic BIOS/TPM changes; document actual host checks. Do not implement later items. Use synthetic fixtures, not actual personal data. Real external effects require separate operator authorization.

## Definition of done
- Dependencies inspected and satisfied; no speculative future work.
- Implement item with small cohesive diff and documented material decisions.
- Run build, relevant tests and regression checks; record exact commands/results, including unverified criteria.
- Review diff for unnecessary abstraction, privacy leakage, unsafe side effects and scope creep.
- Update STATUS.md with actual results, blockers and next ready item; stop for human review.
