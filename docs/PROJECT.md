# PrivacyPipe — project charter

A self-hosted privacy request manager for individuals and authorized family members, initially operated by a single self-hosting user. Long-term intent: public open-source repository, community-maintained C# broker adapters, no centralized service or mandatory cost borne by the maintainer. Users supply their own machine, mailbox and optional AI access; their provider fees are their own.

## Four functional layers
1. Discovery: grow a registry from public broker directories and official public sources; discover matching records using permissible public/official opt-out mechanisms or direct authorized inquiries. No assumption that every broker exposes records.
2. Routine removal: deterministic requests via official channels, response tracking, wait periods, follow-ups, verification and recurring monitoring.
3. Exceptions: queue unfamiliar forms, paperwork and ambiguous responses; optional bring-your-own-agent assistance in a restricted environment. Alternate official channels before human challenge handling. Human approval for sensitive disclosure.
4. Maintenance: detect changes, consolidate failures, produce sanitized reports and optional suggestions. Human maintainers implement/review/test/release changes; no self-modifying runtime.

## Primary goals
- Reduce user work without misrepresenting identities, annoying brokers or sending repeated unnecessary requests.
- Distinguish completed requests from actually confirmed removals.
- Remain functional across reboots, disconnected workers and unavailable AI.
- Be deterministic wherever feasible; optional AI for ambiguous work, with usage budgets.
- Track recurrence and generate evidence for appropriate escalation, not assume wrongdoing from recurrence alone.
- Make new adapters easy to add without changing the core or introducing a custom DSL.

## Non-goals
Not a data brokerage, investigative people-search, mass-mailing service, credential harvesting tool, anti-bot evasion tool, legal advice service, or SaaS. No promise of complete internet coverage or universal removal rights. No unattended regulatory complaint submission or self-deploying patches. No central telemetry by default. Do not implement a generalized browser/agent control platform.

## Delivery
First demonstrate a safe end-to-end case on authorized channels with operator-approved live activation; then extend browser support and monitoring, then public release. No real personal data in this repository.
