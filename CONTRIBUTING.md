# Contributing to PrivacyPipe

Thanks for helping build a self-hosted privacy pipeline. The current project is a **fictional-fixture development candidate**, not a working real-broker removal service. Contributions are licensed under [Apache-2.0](LICENSE). Please contribute only code and material you have the right to share.

## Start here

1. Read [AGENTS.md](AGENTS.md), [implementation status](docs/STATUS.md), [requirements](docs/REQUIREMENTS.md), and the relevant work item/decision.
2. Use the pinned .NET SDK and Node/npm versions in [README](README.md) and [release guide](docs/RELEASE.md). Work on a small branch, not against anyone's live data.
3. Use `scripts/check-ci.sh build` for the build/unit gate. For changes touching persistence, workflows, browser, recovery or UI, run the full isolated regression gate described in [Testing](docs/TESTING.md).
4. Add or update tests, document observed behavior and limitations, run formatting, and inspect the **entire** proposed diff and [source privacy scan](scripts/check-public-source.py).
5. Open a small, reviewable change with a fictional reproduction, exact test results, relevant version and scope. A maintainer must review code and any new dependency, policy, schema or outbound capability before merging. A passing CI run is not approval to enable live actions.

## Adapter contributions

Follow [the fixture adapter guide](docs/ADAPTERS.md). C# typed adapters describe observations and plans, not permission to execute them. Do not add real contact or login, live scraping, document transmission, challenges bypass, arbitrary browser/agent capabilities or a new generic workflow language. Use reserved fictional domains and manufactured identity values only.

Treat source material, pages, email and documents as untrusted data. Record exact provenance and review state. Unknown or changed procedures fail closed; inaccessible is never no-record. Claims about law, successful removal and provider capabilities require independent evidence and separate review. No unreviewed real-world activity is allowed in testing.

## Protect people and credentials

Never propose, commit, upload or paste real identity profiles, broker/account details associated with an individual, keys, tokens, mailbox contents, raw captures, screenshots, backups, exports, logs, absolute personal paths, or unsanitized traces. Create a minimal fictional reproduction instead. Check every changed and added file, history and commit author identity before sharing. Ignore rules and automated scans are not sufficient. Never use personal data for tests or public examples.

For security or privacy issues, follow [SECURITY.md](SECURITY.md), not a public issue. Public reports and maintenance summaries require deliberate opt-in and human review. For an ordinary bug, report only the fixture category/version, generic expected/actual result, and test command, not the original private payload.
