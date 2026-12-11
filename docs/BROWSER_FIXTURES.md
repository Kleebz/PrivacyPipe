# Offline browser fixture tests

The optional browser worker is an inert process for fictional fixture previews, not a live connector. It takes one opaque typed task on stdin with `--fixture-preview` and emits an enum outcome. No task or credential is sent to a remote service.

Build the locked .NET solution. Install the corresponding test-only Chromium Headless Shell into the ignored workspace artifacts directory (Linux x86-64 example):

```sh
export PLAYWRIGHT_BROWSERS_PATH="$PWD/artifacts/browser-runtime"
driver="$HOME/.nuget/packages/microsoft.playwright/1.64.1/.playwright"
"$driver/node/linux-x64/node" "$driver/package/cli.js" install chromium --only-shell
scripts/test-browser.sh
```

The installation downloads the pinned public browser test runtime; it is not published or committed. The actual test script runs with no external network routes. Some distributions may need Playwright-supported OS libraries; do not alter system dependencies automatically. The worker does not open arbitrary URLs or reuse a user's browser profile. See [the decision](decisions/023-browser-worker.md).
