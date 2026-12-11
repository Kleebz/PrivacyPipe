# 031 — Dashboard verification

- Official [Svelte 5](https://svelte.dev/docs/svelte/what-are-runes) and [Vite 8](https://vite.dev/guide/) toolchain docs verified. Exact npm package versions/lock, local build only.
- `scripts/build-dashboard.sh`: svelte-check 0 errors/warnings; production bundle built (HTML, CSS and JS only, source maps disabled).
- `scripts/test-dashboard.sh`: 3 actual headless browser tests against a local synthetic API fixture inside a no-external-route namespace: populated counts/current verified vs reported, bounded case history and recurrence, mobile 390px viewport without document overflow, no token in DOM/storage/cookies, sign-out, empty/access-denied/API error states. Visually inspected the fictional overview screenshot (ignored artifact, no upload).
- `dotnet build PrivacyPipe.slnx -c Release --no-restore -m:2 -nodeReuse:false`: zero warnings/errors after fixing Referrer-Policy header compilation.
- `scripts/test-persistence.sh`: 33 passed (1 migration, 26 infrastructure, 3 actual API, 3 after PostgreSQL restart). Added owner/service/anonymous denial, exact separate counts of one reported-only, verified and no-record outcome, seven history entries, cross-owner denial, sanitized data and unknown static asset denial.
- `npm audit --prefix web --audit-level=high`: zero vulnerabilities reported, including dev dependencies. No new .NET migration. Prior 030 full backend/Temporal/recovery/browser suites passed; final regression will rerun.
