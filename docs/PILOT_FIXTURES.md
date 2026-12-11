# Pilot adapter fixtures (018)

These are invented procedure families for offline testing, not real brokers or claims about any real site's terms. Their source records are explicitly `FictionalFixture` and point only to reserved .invalid hosts. The reviewed procedure here is the source of truth; no URL is fetched. The review date is supplied explicitly to the fixture registry factory. Nothing is automatically seeded into a real application deployment.

| Fixture site ID | Adapter key / version | Reviewed fictional procedure | Expected behavior |
|---|---|---|---|
| `pilot-fixture-directory-email` | `pilot-directory-email` / 1.0 | Read-only listing snapshot; one reviewed opt-out email channel | Observe only the supplied profile's captured data; known candidate can produce matched-removal metadata. Explicit no-record is not a match or removal. |
| `pilot-fixture-manual-form` | `pilot-manual-form` / 1.0 | Read-only listing snapshot; manual form requires human review | Even a known candidate yields a human-review handoff, not a form submission plan. Access restrictions and changed procedures require review. |
| `pilot-fixture-direct-inquiry` | `pilot-direct-inquiry` / 1.0 | Inquiry channel, no public listing capability | Discovery unsupported; direct inquiry preview explicitly has no candidate ID and cannot claim a listing or deletion. |

All three have explicitly authored fixture-only provenance and one canonical organization each. Simulate a proposed minimum wait of 14 days and at most two follow-ups subject to central policy. These are not real broker policies. The adapter guard requires the exact reviewed site/organization, capabilities, version, home/procedure provenance, channel metadata and policy. A changed snapshot revision or reviewed metadata produces a typed review handoff rather than a plan. A missing capture is not no-record. No guessed destinations or fallback channels.

## Preview and response

Explicitly registered adapters produce only plan metadata. The owner-scoped preview service checks profile authorization and version before and after planning, validates the returned site/purpose/candidate/channel and requires a unique reviewed fictional channel. Preview text has no identity fields, attachments, invented evidence, legal claims or signature. It is not a send permission. For the email fixture, the regression test attaches a real synthetic high-match observation, checks centralized dry-run eligibility, persists a dry-run intent and prepares the fixed synthetic email template; the fixture email port independently refuses to submit and the fake mailbox receives zero calls. Expected response text is classified by the existing fictional classifier; it is not evidence of an actual removal.

The preview produces a typed `HumanReviewRequired` handoff for unsupported/changed/manual procedures; discovery also persists the existing inaccessible/unsupported result where appropriate. The general durable operator pending-action queue and any live form or inquiry submission are not part of this item.

## Pilot boundary

No real broker was selected or contacted in this approved fictional milestone; no official live procedure, actual channel or live-provider behavior has been verified. Before a representative real pilot can be considered, the maintainer must review current first-party instructions, allowed channel and scope for each explicitly authorized broker, assess and approve concrete adapters, complete the live-provider portion of 016, and pass the pilot gate. No automatic real communications, browser interactions, challenge bypass or real profile data.
