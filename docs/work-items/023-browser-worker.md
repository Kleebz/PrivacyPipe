# 023 — Browser Worker

**Phase:** Exceptions  
**Dependencies:** [013](./013-temporal-host.md); [011](./011-policy.md); [022](./022-pending-actions.md)  
**Requirements:** R17 R18 R20 R25

## Read before implementation
- [Engineering instructions](../../AGENTS.md)
- [Current implementation handoff](../STATUS.md)
- [Requirements](../REQUIREMENTS.md) — focus on IDs above
- [Architecture](../ARCHITECTURE.md) — relevant component/state sections only
- [Security](../SECURITY.md) and [Testing](../TESTING.md) — relevant controls and gates
- [Accepted/proposed decisions](../decisions/001-design-baseline.md)

## Objective
Optional permitted browser task worker.

## In scope
Use supported Playwright headless interaction on official channels; task intent, checkpoint, expiry and opaque session reference; scoped worker credential, isolated context, approved navigation only; challenge detection and official alternative selection.

## Acceptance criteria and required tests
Fictional local site shows task resume/retry, offline queue, challenge pending, disallowed destination and expired session; no CAPTCHA solving or evasion; no raw session state in logs.

## Out of scope / constraints
No broad crawling, arbitrary navigation, or unattended GUI promise. Do not implement later items. Use synthetic fixtures, not actual personal data. Real external effects require separate operator authorization.

## Definition of done
- Dependencies inspected and satisfied; no speculative future work.
- Implement item with small cohesive diff and documented material decisions.
- Run build, relevant tests and regression checks; record exact commands/results, including unverified criteria.
- Review diff for unnecessary abstraction, privacy leakage, unsafe side effects and scope creep.
- Update STATUS.md with actual results, blockers and next ready item; stop for human review.
