# 023 — Browser worker verification

- Official [Playwright network routing guidance](https://playwright.dev/dotnet/docs/network) and [Microsoft.Playwright NuGet 1.64.1](https://www.nuget.org/packages/Microsoft.Playwright/1.64.1) inspected. Pinned test runtime installed in ignored artifacts; platform fallback notice on this Linux distribution, actual tests passed.
- `dotnet restore PrivacyPipe.slnx --locked-mode`, `dotnet build PrivacyPipe.slnx -c Release --no-restore`, formatting and model check: passed; zero build warnings/errors, no model drift.
- `scripts/test-browser.sh`: five actual Chromium test cases plus separate executable-process preview check passed in a network namespace; fixture form preview, challenge stop, blocked unexpected navigation, unavailable/retry and expired task. No browser state exported.
- `dotnet test PrivacyPipe.slnx -c Release --no-build --no-restore --filter 'TestCategory!=Integration'`: 65 passed. Browser tests intentionally run separately.
- `scripts/test-persistence.sh`: 28 passed (1 migration, 22 infrastructure, 2 API, 3 after restart). New isolated virtual-time test verifies offline queue, one-task secret redaction, duplicate/replaced lease, retry preserving checkpoint, challenge creates typed human review, reviewed alternate only, expiry, revocation and no extra contact reservation. No real broker.
- `scripts/test-temporal.sh`: 7 passed plus repeated migration, `scripts/test-workflow-time.sh`: 3 passed. **108 distinct tests**, plus standalone process smoke check.
- `dotnet list PrivacyPipe.slnx package --vulnerable --include-transitive`: no vulnerable packages reported by configured NuGet source for 15 projects; this is not a browser runtime security audit. `git diff --check`: passed. No commit or staging.

Only synthetic static HTML and route interruption were exercised. Real browser site compatibility, real session restoration, production process sandbox/deployment and external channels are not authorized or verified.
