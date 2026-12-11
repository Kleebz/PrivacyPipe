# Discovery development (offline)

The Discovery phase is **fixture-only**. No network client, browser, external broker query, submission, identity enrichment, or access-control workaround is implemented. The private API remains dry-run and has no discovery execution endpoint. This pipeline is available to the application/test code, not a deployed broker service.

## Stages

1. **Reviewed registry:** organization/site stable keys, explicit verified aliases and relationships, documented source/review time, channels, capabilities, policy and adapter version. Manual reviewed typed input, no automatic inference or fetching. The initial fixtures use reserved `.invalid` destinations and do not represent real brokers.
2. **Explicit fixture adapter:** exact key/version lookup, declared capability and enabled reviewed channel. No transport or dispatch primitive. Missing fixture/access restriction/unsupported are not no-record.
3. **Comparison:** one authorized profile and one supplied transient observation; conservative deterministic reasons and high/ambiguous/no-match labels. No identity search across people and no probability percentage. See [initial matching rules](decisions/008-matching.md).
4. **Record:** persist scoped run status and minimal encrypted derived findings (opaque observation IDs, timestamps, structured reason codes); discard unrelated records and all raw comparison values. Explicit no-record is distinct from candidates that did not match. Do not infer removal, consent or permission to send from these results.

## Execution boundaries

The caller explicitly supplies one profile and up to ten opaque site work items in `DiscoveryPipeline.RunBatchAsync`. The pipeline serializes calls within each application scope (one outstanding fixture observation), defaults to five-second asynchronous observation deadline, and never starts overlapping adapter work in that scope while a timed-out task is unsettled. Cancellation is propagated; a trusted adapter must not synchronously block. No automatic schedules or durable worker orchestration are provided yet.

Active owner/scope check precedes adapter invocation; non-fixture sites are blocked before adapter resolution. After observing, identifying fields are fetched only for candidates, and current profile authorization/version is checked again. The repository locks the current profile row for an atomic write. Revoked, unowned, scope-denied or changed profiles cannot create findings. Repeat request identity is scoped to operator/profile/site; an outdated profile version cannot reuse a previous result. Repeat observations deduplicate by operator/profile/site/observation ID/profile version; immutable evidence conflicts are rejected. Protected findings are bound cryptographically to the same scope, including site and profile version.

No removal requests are planned or dispatched by discovery. Direct inquiry, central outbound policy, real source approval, worker execution and recurring scheduling remain separate future work requiring approval.

## Tests

Use the [development commands](../README.md#development), including `scripts/test-persistence.sh` after the Release build. Registry and discovery tests use fixture domains and an isolated disposable PostgreSQL instance; matching/adapter tests are pure in-memory synthetic comparisons and pass with no network routes.
