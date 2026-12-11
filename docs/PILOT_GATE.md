# Core-engine pilot gate (019)

**Synthetic gate: exercised. Live pilot: blocked.**

The test harness combines the reviewed fictional listing/email adapter, scoped discovery and high-match attachment, preview, centralized policy, durable outbox, Outlook-shaped mock provider, protected receipt, reply correlation, duplicate suppression and real Temporal workflow. Two independent synthetic profiles receive one fictional removal confirmation and one fictional no-record response. One mock submission returns 202 without a receipt; the other returns an uncertain 503. Neither is blindly retried. Positive fictional receipt and correlated response evidence are required. Replies and duplicate wake signals are persisted while the worker is off; actual Temporal and app database containers are stopped/restarted, and a new worker converges each attempt to its separate terminal outcome. No-record is not counted as a deletion.

The live gate is unconditional in the current implementation: non-dry-run policy returns LiveDisabled, the default worker runs only the inert fixture, real registry routes aren't executable, and the Outlook provider is fixture-only. A fictional receipt/result is **not** evidence of any real-world removal.

## Remaining gate checklist

No real destination, actual payload, Microsoft account or broker has been selected or approved for a pilot. Before any later pilot review, complete the missing supported provider and real-channel validation work, verify current published channel instructions and permission, review the smallest necessary disclosure for an expressly authorized profile, and validate real provider identity/correlation/revocation, secure deployment, backup/restore and least privilege. Require a separate explicit operator decision and narrowly scoped authorization for any real effects. Do not automatically activate the pilot or infer authorization from this test result. Actual live outcome is unverified.

The adaptive monitoring and review-queue items can proceed locally against fictional data; this gate does not authorize live scheduling or contact.
