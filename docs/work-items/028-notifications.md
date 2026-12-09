# 028 — Notifications

**Phase:** Maintenance  
**Dependencies:** [021](./021-recurrence.md); [022](./022-pending-actions.md)  
**Requirements:** R23 R24 R25

## Read before implementation
- [Engineering instructions](../../AGENTS.md)
- [Current implementation handoff](../STATUS.md)
- [Requirements](../REQUIREMENTS.md) — focus on IDs above
- [Architecture](../ARCHITECTURE.md) — relevant component/state sections only
- [Security](../SECURITY.md) and [Testing](../TESTING.md) — relevant controls and gates
- [Accepted/proposed decisions](../decisions/001-design-baseline.md)

## Objective
Daily actions and weekly summaries.

## In scope
Use interchangeable notifier seam with initial email option; aggregate count/status by digest; urgent category with deduplication; configure recipient, schedule/time zone and PII-free summaries.

## Acceptance criteria and required tests
Virtual-time digest tests prevent repeated notifications; time-zone and missing-channel cases; no identifiers in defaults; notification failure does not block removals.

## Out of scope / constraints
Telegram/ntfy future optional providers. Do not implement later items. Use synthetic fixtures, not actual personal data. Real external effects require separate operator authorization.

## Definition of done
- Dependencies inspected and satisfied; no speculative future work.
- Implement item with small cohesive diff and documented material decisions.
- Run build, relevant tests and regression checks; record exact commands/results, including unverified criteria.
- Review diff for unnecessary abstraction, privacy leakage, unsafe side effects and scope creep.
- Update STATUS.md with actual results, blockers and next ready item; stop for human review.
