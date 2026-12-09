# 036 — Public Readiness

**Phase:** Release  
**Dependencies:** [028](./028-notifications.md); [029](./029-retention.md); [035](./035-release.md)  
**Requirements:** R20 R21 R25 R28 R29 R32

## Read before implementation
- [Engineering instructions](../../AGENTS.md)
- [Current implementation handoff](../STATUS.md)
- [Requirements](../REQUIREMENTS.md) — focus on IDs above
- [Architecture](../ARCHITECTURE.md) — relevant component/state sections only
- [Security](../SECURITY.md) and [Testing](../TESTING.md) — relevant controls and gates
- [Accepted/proposed decisions](../decisions/001-design-baseline.md)

## Objective
Prepare community release with quality gates.

## In scope
Choose license with owner (Apache-2.0 proposed), README, contributor/adapter guide, security reporting, sanitized issue templates, CI test/build and release documentation, known limitations; review threat model and pilot status.

## Acceptance criteria and required tests
New contributor can add fixture adapter and run tests; repository scanned for secrets/PII; all release gates documented with actual results; license approved; public sharing opt-in.

## Out of scope / constraints
No claiming universal legal coverage, guaranteed removals or unverified provider pricing. Do not implement later items. Use synthetic fixtures, not actual personal data. Real external effects require separate operator authorization.

## Definition of done
- Dependencies inspected and satisfied; no speculative future work.
- Implement item with small cohesive diff and documented material decisions.
- Run build, relevant tests and regression checks; record exact commands/results, including unverified criteria.
- Review diff for unnecessary abstraction, privacy leakage, unsafe side effects and scope creep.
- Update STATUS.md with actual results, blockers and next ready item; stop for human review.
