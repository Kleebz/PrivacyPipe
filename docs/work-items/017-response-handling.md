# 017 — Response Handling

**Phase:** Core workflow  
**Dependencies:** [014](./014-removal-workflow.md); [015](./015-email-port.md)  
**Requirements:** R07 R08 R12 R25

## Read before implementation
- [Engineering instructions](../../AGENTS.md)
- [Current implementation handoff](../STATUS.md)
- [Requirements](../REQUIREMENTS.md) — focus on IDs above
- [Architecture](../ARCHITECTURE.md) — relevant component/state sections only
- [Security](../SECURITY.md) and [Testing](../TESTING.md) — relevant controls and gates
- [Accepted/proposed decisions](../decisions/001-design-baseline.md)

## Objective
Correlate and interpret known replies deterministically.

## In scope
Use thread/message/request evidence rather than arbitrary sender text; classify acknowledgments, deadlines, removal, suppression, no record, refusal, action needed and ambiguous. Record minimized correspondence; safe plain content handling.

## Acceptance criteria and required tests
Duplicate/late reply handled; spoofed/ambiguous reply cannot close arbitrary case; deadline update delays reminders; no-record resolution accurate; untrusted instructions ignored.

## Out of scope / constraints
No automatic arbitrary links or attachments. Do not implement later items. Use synthetic fixtures, not actual personal data. Real external effects require separate operator authorization.

## Definition of done
- Dependencies inspected and satisfied; no speculative future work.
- Implement item with small cohesive diff and documented material decisions.
- Run build, relevant tests and regression checks; record exact commands/results, including unverified criteria.
- Review diff for unnecessary abstraction, privacy leakage, unsafe side effects and scope creep.
- Update STATUS.md with actual results, blockers and next ready item; stop for human review.
