# 008 — Matching

**Phase:** Discovery  
**Dependencies:** [003](./003-profile-domain.md); [004](./004-protected-storage.md); [007](./007-adapter-contract.md)  
**Requirements:** R04 R05

## Read before implementation
- [Engineering instructions](../../AGENTS.md)
- [Current implementation handoff](../STATUS.md)
- [Requirements](../REQUIREMENTS.md) — focus on IDs above
- [Architecture](../ARCHITECTURE.md) — relevant component/state sections only
- [Security](../SECURITY.md) and [Testing](../TESTING.md) — relevant controls and gates
- [Accepted/proposed decisions](../decisions/001-design-baseline.md)

## Objective
Deterministic evidence-based identity resolution.

## In scope
Normalize names, phone/address/email where justified, compare independent corroboration, contradictions and freshness; reason codes; explicit high/ambiguous/no match categories. Set conservative thresholds using labeled synthetic cases.

## Acceptance criteria and required tests
Same name alone never high; conflicts downgrade; missing/masked attributes handled; exact strong corroboration and stale data evaluated; explainable, reproducible outputs.

## Out of scope / constraints
No third-party bulk enrichment or AI confidence percentage. Do not implement later items. Use synthetic fixtures, not actual personal data. Real external effects require separate operator authorization.

## Definition of done
- Dependencies inspected and satisfied; no speculative future work.
- Implement item with small cohesive diff and documented material decisions.
- Run build, relevant tests and regression checks; record exact commands/results, including unverified criteria.
- Review diff for unnecessary abstraction, privacy leakage, unsafe side effects and scope creep.
- Update STATUS.md with actual results, blockers and next ready item; stop for human review.
