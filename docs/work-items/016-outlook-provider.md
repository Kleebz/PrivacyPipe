# 016 — Outlook Provider

**Phase:** Core workflow  
**Dependencies:** [004](./004-protected-storage.md); [005](./005-auth-api.md); [015](./015-email-port.md)  
**Requirements:** R07 R25 R31

## Read before implementation
- [Engineering instructions](../../AGENTS.md)
- [Current implementation handoff](../STATUS.md)
- [Requirements](../REQUIREMENTS.md) — focus on IDs above
- [Architecture](../ARCHITECTURE.md) — relevant component/state sections only
- [Security](../SECURITY.md) and [Testing](../TESTING.md) — relevant controls and gates
- [Accepted/proposed decisions](../decisions/001-design-baseline.md)

## Objective
Implement supported Outlook delegated OAuth and mail provider.

## In scope
Verify official Graph documentation and applicable permissions; dedicated mailbox onboarding; protected token cache, credential renewal/revocation, cursor persistence, bounded retries and typed failures; integration tests via fake transport.

## Acceptance criteria and required tests
Missing/revoked credentials pause work; refresh failure surfaced; no token logs; unknown send not blindly retried; offline mocked responses validated.

## Out of scope / constraints
No actual mailbox connect/send without separately authorized pilot. Do not implement later items. Use synthetic fixtures, not actual personal data. Real external effects require separate operator authorization.

## Definition of done
- Dependencies inspected and satisfied; no speculative future work.
- Implement item with small cohesive diff and documented material decisions.
- Run build, relevant tests and regression checks; record exact commands/results, including unverified criteria.
- Review diff for unnecessary abstraction, privacy leakage, unsafe side effects and scope creep.
- Update STATUS.md with actual results, blockers and next ready item; stop for human review.
