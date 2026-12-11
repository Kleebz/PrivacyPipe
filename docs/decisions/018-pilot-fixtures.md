# 018 — Representative adapter fixtures

Use three small C# fixture adapters instead of a generic workflow language: listing/email, listing/manual-form, inquiry-only. Inject bounded synthetic discovery results per opaque profile and revision, and require exact reviewed fixture metadata. Matched planning only recognizes a candidate actually present in that profile's capture; direct inquiry explicitly has no candidate. Form, changed procedure and access restriction return typed human review results. See [fixture procedure and selection](../PILOT_FIXTURES.md).

Add a narrow owner-scoped, dry-run-only plan preview with no destination/payload execution capability. It checks current authorization/version and validates returned metadata against the reviewed registry. Unsupported/changed results contain no plan and become typed review handoffs; the general durable operator pending-action queue is deferred to its own work item. Existing policy/outbox remains the authority for a permitted simulation. No new dependency, migration, transport, real source or automatic action.

The approved scope is fictional route validation only; the original real-broker selection/procedure review portion of 018 is not implemented or verified.
