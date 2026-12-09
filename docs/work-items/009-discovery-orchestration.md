# 009 — Discovery Orchestration

**Phase:** Discovery  
**Dependencies:** [006](./006-broker-registry.md); [007](./007-adapter-contract.md); [008](./008-matching.md)  
**Requirements:** R03 R04 R05 R06 R28

## Read before implementation
- [Engineering instructions](../../AGENTS.md)
- [Current implementation handoff](../STATUS.md)
- [Requirements](../REQUIREMENTS.md) — focus on IDs above
- [Architecture](../ARCHITECTURE.md) — relevant component/state sections only
- [Security](../SECURITY.md) and [Testing](../TESTING.md) — relevant controls and gates
- [Accepted/proposed decisions](../decisions/001-design-baseline.md)

## Objective
Build scoped read-only discovery pipeline.

## In scope
Schedule/execute supported observation requests via approved channels with bounded concurrency/timeouts; process only authorized profile matches, minimal protected evidence, freshness and capability status; persist results. Direct inquiries remain future outbound actions.

## Acceptance criteria and required tests
Fictional discovery result maps to correct profile/site; unsupported and inaccessible distinguished from no record; repeat observation idempotent; unrelated records discarded; dry-run prevents live egress.

## Out of scope / constraints
No site-specific scraping or access-control workarounds. Do not implement later items. Use synthetic fixtures, not actual personal data. Real external effects require separate operator authorization.

## Definition of done
- Dependencies inspected and satisfied; no speculative future work.
- Implement item with small cohesive diff and documented material decisions.
- Run build, relevant tests and regression checks; record exact commands/results, including unverified criteria.
- Review diff for unnecessary abstraction, privacy leakage, unsafe side effects and scope creep.
- Update STATUS.md with actual results, blockers and next ready item; stop for human review.
