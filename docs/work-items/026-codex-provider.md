# 026 — Codex Provider

**Phase:** Exceptions  
**Dependencies:** [025](./025-agent-contract.md)  
**Requirements:** R19 R25

## Read before implementation
- [Engineering instructions](../../AGENTS.md)
- [Current implementation handoff](../STATUS.md)
- [Requirements](../REQUIREMENTS.md) — focus on IDs above
- [Architecture](../ARCHITECTURE.md) — relevant component/state sections only
- [Security](../SECURITY.md) and [Testing](../TESTING.md) — relevant controls and gates
- [Accepted/proposed decisions](../decisions/001-design-baseline.md)

## Objective
Integrate Codex as first optional provider.

## In scope
Verify supported invocation and authentication mechanisms; user-supplied local agent configuration; restricted execution environment, sanitized prompts/output, cancel/timeout, actual usage if available; operator opt-in and exception approval.

## Acceptance criteria and required tests
Mock command transport tests output schema, cancellation, quota/unavailable states; secrets and personal data withheld; no arbitrary shell/repo write/network by runtime agent; documented setup.

## Out of scope / constraints
No live paid calls in CI; no assumption user plan supports any specific API. Do not implement later items. Use synthetic fixtures, not actual personal data. Real external effects require separate operator authorization.

## Definition of done
- Dependencies inspected and satisfied; no speculative future work.
- Implement item with small cohesive diff and documented material decisions.
- Run build, relevant tests and regression checks; record exact commands/results, including unverified criteria.
- Review diff for unnecessary abstraction, privacy leakage, unsafe side effects and scope creep.
- Update STATUS.md with actual results, blockers and next ready item; stop for human review.
