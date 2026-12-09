# 004 — Protected Storage

**Phase:** Identity  
**Dependencies:** [003](./003-profile-domain.md)  
**Requirements:** R02 R25 R26

## Read before implementation
- [Engineering instructions](../../AGENTS.md)
- [Current implementation handoff](../STATUS.md)
- [Requirements](../REQUIREMENTS.md) — focus on IDs above
- [Architecture](../ARCHITECTURE.md) — relevant component/state sections only
- [Security](../SECURITY.md) and [Testing](../TESTING.md) — relevant controls and gates
- [Accepted/proposed decisions](../decisions/001-design-baseline.md)

## Objective
Protect identifiers and evidence before using them externally.

## In scope
Implement audited scoped storage for sensitive profile fields and evidence references with vetted encryption, key versioning, secrets configuration; migration of any synthetic plaintext records; remove raw values from logs.

## Acceptance criteria and required tests
Round trip and tamper rejection; lost key fails closed; access denied across profiles; no raw fixture data in captured logs or DB secret fields; key rotation approach documented.

## Out of scope / constraints
No upload or outbound document disclosure. Do not implement later items. Use synthetic fixtures, not actual personal data. Real external effects require separate operator authorization.

## Definition of done
- Dependencies inspected and satisfied; no speculative future work.
- Implement item with small cohesive diff and documented material decisions.
- Run build, relevant tests and regression checks; record exact commands/results, including unverified criteria.
- Review diff for unnecessary abstraction, privacy leakage, unsafe side effects and scope creep.
- Update STATUS.md with actual results, blockers and next ready item; stop for human review.
