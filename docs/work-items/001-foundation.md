# 001 — Foundation

**Phase:** Foundation  
**Dependencies:** None  
**Requirements:** R20 R22 R28 R29

## Read before implementation
- [Engineering instructions](../../AGENTS.md)
- [Current implementation handoff](../STATUS.md)
- [Requirements](../REQUIREMENTS.md) — focus on IDs above
- [Architecture](../ARCHITECTURE.md) — relevant component/state sections only
- [Security](../SECURITY.md) and [Testing](../TESTING.md) — relevant controls and gates
- [Accepted/proposed decisions](../decisions/001-design-baseline.md)

## Objective
Establish a minimal buildable C# solution and engineering conventions.

## In scope
Inspect repo and select supported .NET LTS; create only domain/application and unit-test projects needed now; add pinned SDK/dependency strategy, .gitignore for secrets/build artifacts, build/test scripts or documented commands, formatting conventions and a small deterministic smoke test. No application features.

## Acceptance criteria and required tests
Clean checkout builds and tests using documented commands; test fails if expected result is altered; no secrets, empty speculative projects, external services or AI needed.

## Out of scope / constraints
Toolchain versions and baseline commands recorded. Do not implement later items. Use synthetic fixtures, not actual personal data. Real external effects require separate operator authorization.

## Definition of done
- Dependencies inspected and satisfied; no speculative future work.
- Implement item with small cohesive diff and documented material decisions.
- Run build, relevant tests and regression checks; record exact commands/results, including unverified criteria.
- Review diff for unnecessary abstraction, privacy leakage, unsafe side effects and scope creep.
- Update STATUS.md with actual results, blockers and next ready item; stop for human review.
