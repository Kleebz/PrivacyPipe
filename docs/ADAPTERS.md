# Contributing a fixture adapter

This guide is deliberately limited to **fictional, offline** adapters. Read [Discovery](DISCOVERY.md), [security](SECURITY.md), [representative pilot fixtures](PILOT_FIXTURES.md) and [contribution rules](../CONTRIBUTING.md). Do not capture real broker pages or opt-out forms or add live communication. No real provider or broker integration is enabled.

## A first runnable adapter

Open [ContributorExampleTests.cs](../tests/PrivacyPipe.Brokers.Tests/ContributorExampleTests.cs). It contains a complete, test-only read-only listing adapter with a unique key/version, reviewed fictional registry metadata on reserved `.invalid` domains, typed captured outcomes, and no runtime registration. Run from the repo root:

```sh
dotnet restore PrivacyPipe.slnx --locked-mode
dotnet test tests/PrivacyPipe.Brokers.Tests -c Release --no-restore --filter FullyQualifiedName~ContributorExampleTests
```

To try a new fixture locally:

1. Copy the example into a new clearly named test file and choose distinct fictional site/organization/adapter slugs and version. Review all metadata including provenance, channel capabilities and policy. The catalog resolves an exact adapter key/version, not a guessed domain.
2. Implement `IFixtureBrokerAdapter` in ordinary C#. Keep typed observations in `DiscoveryBatch`; inject a bounded fictional capture collection keyed by opaque profile/site. Add no network, mailbox, agent, browser or filesystem transport.
3. Check cancellation, exact reviewed metadata, supported capabilities, enabled channels and current fixture revision before interpreting a capture. A changed procedure, restricted access or missing capture produces its own typed failure, never a no-record result.
4. For this read-only adapter, `PlanAsync` returns unsupported. Existing fictional plan adapters are reference examples of metadata-only planning; they do not send. Do not expand the example into a real execution workflow. Authorization, matching, contact policy and persistence remain in the application services.
5. Register explicitly in a test-only `AdapterCatalog`. Assert known candidates, an explicitly captured no-record, missing capture, changed/disabled procedure, unsupported capability, access restriction and cancellation. Use `AdapterContractAssertions` to verify that success and failure payload contracts remain consistent. Check redaction (no raw identity fields in output/logs). Add integration coverage if changing persistence or pipeline behavior.
6. Run all broker contract tests and the appropriate regression suite from [Testing](TESTING.md). Submit only code and manufactured fixtures with version/provenance and actual test results. Human review is required before an adapter goes into the shared fictional catalog.

The example is intentionally unregistered outside the test suite. The fixture adapter interface has no execution primitive. Real source approval, provider implementation and live pilot decisions are separate blocked work, not a contributor exercise.
