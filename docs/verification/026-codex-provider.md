# 026 — Codex mock provider verification

Official invocation, schema, JSONL event usage and authentication documentation inspected; no actual user account, CLI invocation, paid call or external connection.

- `dotnet build PrivacyPipe.slnx -c Release --no-restore`: passed, 0 warnings/errors before and after nullable numeric usage migration.
- `dotnet test PrivacyPipe.slnx -c Release --no-build --no-restore --filter 'TestCategory!=Integration'`: 81 passed, including six Codex mock cases for explicit opt-in, fixed restricted plan, structured output/usage counters, quota/unavailable/denied, malformed/tool/oversized events and cancellation.
- `scripts/test-persistence.sh`: 29 passed (1 migration, 23 infrastructure, 2 API, 3 after restart). Existing agent ledger test verifies optional reported counters are persisted and replayed without a second call; counters are mock values, not measured provider spend.
- `scripts/test-browser.sh`: 5 actual isolated browser tests plus executable preview smoke check passed. `scripts/test-temporal.sh`: 7 real workflow integration passed (plus repeated app migration). `scripts/test-workflow-time.sh`: 3 passed. **125 distinct tests**, plus process smoke check across the four suites.
- Formatting completed. No new dependency, no repository change by an agent, no tools run through mock provider. Real isolated transport, supported account entitlement, usage and cost remain unverified and require separate approval.
