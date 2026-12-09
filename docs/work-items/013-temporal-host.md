# 013 — Temporal Host

**Phase:** Core workflow  
**Dependencies:** [002](./002-persistence.md); [005](./005-auth-api.md)  
**Requirements:** R16 R17 R27 R31

## Read before implementation
- [Engineering instructions](../../AGENTS.md)
- [Current implementation handoff](../STATUS.md)
- [Requirements](../REQUIREMENTS.md) — focus on IDs above
- [Architecture](../ARCHITECTURE.md) — relevant component/state sections only
- [Security](../SECURITY.md) and [Testing](../TESTING.md) — relevant controls and gates
- [Accepted/proposed decisions](../decisions/001-design-baseline.md)

## Objective
Stand up self-hosted Temporal and standard worker.

## In scope
Compose with isolated persistence and private auth/network configuration; .NET worker host, task queue, health, cancellation and dummy ID-only workflow; document boot/service behavior.

## Acceptance criteria and required tests
Workflow completes in test environment; server and worker restart preserve state; offline worker resumes when available; history contains no PII.

## Out of scope / constraints
Do not install AI or browser yet. Do not implement later items. Use synthetic fixtures, not actual personal data. Real external effects require separate operator authorization.

## Definition of done
- Dependencies inspected and satisfied; no speculative future work.
- Implement item with small cohesive diff and documented material decisions.
- Run build, relevant tests and regression checks; record exact commands/results, including unverified criteria.
- Review diff for unnecessary abstraction, privacy leakage, unsafe side effects and scope creep.
- Update STATUS.md with actual results, blockers and next ready item; stop for human review.
