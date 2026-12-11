# Security reporting

PrivacyPipe is currently an unreleased fictional-fixture application. It is not authorized for use with actual personal data, provider accounts or broker contacts. The [security design](docs/SECURITY.md) and [release gates](docs/PUBLIC_READINESS.md) describe the controls and remaining gaps; no production version is currently supported.

## Responsible reporting

Do not publish credentials, personal data, private URLs, raw captures, exploit instructions, logs or screenshots in issues, pull requests or discussions. Do not test against real brokers, other people's profiles, services or data. Reproduce concerns only with the local synthetic fixtures you control.

A private security reporting channel must be configured and checked by the maintainer before community reports or a public release are accepted. Once a GitHub public repository is approved, enable [private vulnerability reporting](https://docs.github.com/en/code-security/how-tos/report-and-fix-vulnerabilities/configure-vulnerability-reporting/configure-for-a-repository) and verify the private reporting form is available; do not open public issue intake until that is done. Until then, use only an already-established private maintainer contact if available. If there is no private channel, do not post vulnerability details publicly; wait for the private reporting mechanism. Do not assume a public issue is confidential.

For an initial private report, give the version, a concise description and impact, and minimal fictional reproduction or affected test/contract. Omit sensitive values and unnecessary details; agree a secure channel for any further material. The maintainer reviews reports and fixes before release, not via automatic runtime code changes. Public disclosure is opt-in and coordinated after a human privacy review; no response-time guarantee is implied.
