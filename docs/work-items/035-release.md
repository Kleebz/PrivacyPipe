# 035 — Release

**Phase:** Release  
**Dependencies:** [019](./019-pilot-gate.md); [027](./027-maintenance-report.md); [030](./030-ops-recovery.md); [032](./032-dashboard-actions.md); [034](./034-mcp.md)  
**Requirements:** R27 R29 R32

## Read before implementation
- [Engineering instructions](../../AGENTS.md)
- [Current implementation handoff](../STATUS.md)
- [Requirements](../REQUIREMENTS.md) — focus on IDs above
- [Architecture](../ARCHITECTURE.md) — relevant component/state sections only
- [Security](../SECURITY.md) and [Testing](../TESTING.md) — relevant controls and gates
- [Accepted/proposed decisions](../decisions/001-design-baseline.md)

## Objective
Package versioned install and controlled updates.

## In scope
Build pinned Docker images/Compose for core and optional workers; document update check, review release notes, migration backups, compatible rollback; verify current public CI/registry costs and limits; no central AI.

## Acceptance criteria and required tests
Clean install and upgrade from fixture version; rollback/restore tested; secrets not in image; offline agent mode works; reproducible versioned artifacts.

## Out of scope / constraints
No push/publish until explicit approval. Do not implement later items. Use synthetic fixtures, not actual personal data. Real external effects require separate operator authorization.

## Definition of done
- Dependencies inspected and satisfied; no speculative future work.
- Implement item with small cohesive diff and documented material decisions.
- Run build, relevant tests and regression checks; record exact commands/results, including unverified criteria.
- Review diff for unnecessary abstraction, privacy leakage, unsafe side effects and scope creep.
- Update STATUS.md with actual results, blockers and next ready item; stop for human review.
