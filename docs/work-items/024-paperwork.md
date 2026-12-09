# 024 — Paperwork

**Phase:** Exceptions  
**Dependencies:** [022](./022-pending-actions.md)  
**Requirements:** R08 R15 R25 R26

## Read before implementation
- [Engineering instructions](../../AGENTS.md)
- [Current implementation handoff](../STATUS.md)
- [Requirements](../REQUIREMENTS.md) — focus on IDs above
- [Architecture](../ARCHITECTURE.md) — relevant component/state sections only
- [Security](../SECURITY.md) and [Testing](../TESTING.md) — relevant controls and gates
- [Accepted/proposed decisions](../decisions/001-design-baseline.md)

## Objective
Prepare paperwork without unintended disclosures.

## In scope
Generate drafts from approved templates, show required fields and evidence, mark signatures and identity documents as explicit manual approval; retention and expiry; prepare escalation evidence bundle.

## Acceptance criteria and required tests
Missing fields surfaced, no invented signatures/legal claims; previews redacted; approved document operation tied to destination; expired approval rejected.

## Out of scope / constraints
No automatic ID uploads or regulatory complaint filing. Do not implement later items. Use synthetic fixtures, not actual personal data. Real external effects require separate operator authorization.

## Definition of done
- Dependencies inspected and satisfied; no speculative future work.
- Implement item with small cohesive diff and documented material decisions.
- Run build, relevant tests and regression checks; record exact commands/results, including unverified criteria.
- Review diff for unnecessary abstraction, privacy leakage, unsafe side effects and scope creep.
- Update STATUS.md with actual results, blockers and next ready item; stop for human review.
