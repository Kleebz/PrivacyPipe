# 031 — Dashboard

**Phase:** Clients  
**Dependencies:** [005](./005-auth-api.md); [021](./021-recurrence.md); [022](./022-pending-actions.md); [027](./027-maintenance-report.md); [028](./028-notifications.md)  
**Requirements:** R22 R23 R25

## Read before implementation
- [Engineering instructions](../../AGENTS.md)
- [Current implementation handoff](../STATUS.md)
- [Requirements](../REQUIREMENTS.md) — focus on IDs above
- [Architecture](../ARCHITECTURE.md) — relevant component/state sections only
- [Security](../SECURITY.md) and [Testing](../TESTING.md) — relevant controls and gates
- [Accepted/proposed decisions](../decisions/001-design-baseline.md)

## Objective
Svelte dashboard first usable slice.

## In scope
Select supported Svelte toolchain, private API auth, overview and case/attempt history, distinguish verified vs claimed removals, worker health and recurrence list; accessible loading/error/empty state.

## Acceptance criteria and required tests
UI and API tests for scope, counts, empty/error states, responsive layout and no secret leakage; no direct DB access.

## Out of scope / constraints
No UI-specific business logic duplication. Do not implement later items. Use synthetic fixtures, not actual personal data. Real external effects require separate operator authorization.

## Definition of done
- Dependencies inspected and satisfied; no speculative future work.
- Implement item with small cohesive diff and documented material decisions.
- Run build, relevant tests and regression checks; record exact commands/results, including unverified criteria.
- Review diff for unnecessary abstraction, privacy leakage, unsafe side effects and scope creep.
- Update STATUS.md with actual results, blockers and next ready item; stop for human review.
