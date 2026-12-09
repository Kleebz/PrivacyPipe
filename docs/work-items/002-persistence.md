# 002 — Persistence

**Phase:** Foundation  
**Dependencies:** [001](./001-foundation.md)  
**Requirements:** R22 R25 R28 R31

## Read before implementation
- [Engineering instructions](../../AGENTS.md)
- [Current implementation handoff](../STATUS.md)
- [Requirements](../REQUIREMENTS.md) — focus on IDs above
- [Architecture](../ARCHITECTURE.md) — relevant component/state sections only
- [Security](../SECURITY.md) and [Testing](../TESTING.md) — relevant controls and gates
- [Accepted/proposed decisions](../decisions/001-design-baseline.md)

## Objective
Establish PostgreSQL persistence skeleton.

## In scope
Add local Compose database and separate app role; migration convention and integration test harness using isolated database; pin compatible versions; ensure destructive test operations are confined to test DB.

## Acceptance criteria and required tests
Fresh migration and repeat startup work; test DB isolated from runtime; connection failure is clear; secrets absent from Git.

## Out of scope / constraints
No full domain schema or Temporal yet. Do not implement later items. Use synthetic fixtures, not actual personal data. Real external effects require separate operator authorization.

## Definition of done
- Dependencies inspected and satisfied; no speculative future work.
- Implement item with small cohesive diff and documented material decisions.
- Run build, relevant tests and regression checks; record exact commands/results, including unverified criteria.
- Review diff for unnecessary abstraction, privacy leakage, unsafe side effects and scope creep.
- Update STATUS.md with actual results, blockers and next ready item; stop for human review.
