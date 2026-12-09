# 027 — Maintenance Report

**Phase:** Maintenance  
**Dependencies:** [007](./007-adapter-contract.md); [017](./017-response-handling.md); [023](./023-browser-worker.md); [025](./025-agent-contract.md)  
**Requirements:** R20 R21 R25

## Read before implementation
- [Engineering instructions](../../AGENTS.md)
- [Current implementation handoff](../STATUS.md)
- [Requirements](../REQUIREMENTS.md) — focus on IDs above
- [Architecture](../ARCHITECTURE.md) — relevant component/state sections only
- [Security](../SECURITY.md) and [Testing](../TESTING.md) — relevant controls and gates
- [Accepted/proposed decisions](../decisions/001-design-baseline.md)

## Objective
Detect and consolidate adapter failures.

## In scope
Fingerprint by broker, adapter version and failure category; distinguish transient, known unsupported, changed procedure and unknown; sanitized diagnostics; optional bounded suggested repair, link existing known community issue when configured.

## Acceptance criteria and required tests
Repeated failures group rather than trigger repeated model calls; redact fake PII; optional AI produces proposal only; runtime code unchanged.

## Out of scope / constraints
No public upload or automatic issue creation without reviewed opt-in. Do not implement later items. Use synthetic fixtures, not actual personal data. Real external effects require separate operator authorization.

## Definition of done
- Dependencies inspected and satisfied; no speculative future work.
- Implement item with small cohesive diff and documented material decisions.
- Run build, relevant tests and regression checks; record exact commands/results, including unverified criteria.
- Review diff for unnecessary abstraction, privacy leakage, unsafe side effects and scope creep.
- Update STATUS.md with actual results, blockers and next ready item; stop for human review.
