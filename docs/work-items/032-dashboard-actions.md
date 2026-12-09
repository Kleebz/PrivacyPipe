# 032 — Dashboard Actions

**Phase:** Clients  
**Dependencies:** [029](./029-retention.md); [030](./030-ops-recovery.md); [031](./031-dashboard.md)  
**Requirements:** R22 R23 R24

## Read before implementation
- [Engineering instructions](../../AGENTS.md)
- [Current implementation handoff](../STATUS.md)
- [Requirements](../REQUIREMENTS.md) — focus on IDs above
- [Architecture](../ARCHITECTURE.md) — relevant component/state sections only
- [Security](../SECURITY.md) and [Testing](../TESTING.md) — relevant controls and gates
- [Accepted/proposed decisions](../decisions/001-design-baseline.md)

## Objective
Complete operational UI controls.

## In scope
Pending approvals, schedule settings, profile management, maintenance report, pause, audit, export/purge confirmations and notification preferences using existing API policies.

## Acceptance criteria and required tests
Unauthorized actions rejected server-side; expired approval clear; destructive purge confirmed; no PII in maintenance sharing preview; dashboard shows worker offline.

## Out of scope / constraints
No production code editor or autonomous fix deployment. Do not implement later items. Use synthetic fixtures, not actual personal data. Real external effects require separate operator authorization.

## Definition of done
- Dependencies inspected and satisfied; no speculative future work.
- Implement item with small cohesive diff and documented material decisions.
- Run build, relevant tests and regression checks; record exact commands/results, including unverified criteria.
- Review diff for unnecessary abstraction, privacy leakage, unsafe side effects and scope creep.
- Update STATUS.md with actual results, blockers and next ready item; stop for human review.
