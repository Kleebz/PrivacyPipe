# 025 — Agent contract verification

- `dotnet build PrivacyPipe.slnx -c Release --no-restore`: passed, 0 warnings/errors; new durable usage-ledger migration generated with ephemeral design-time secret.
- `dotnet test PrivacyPipe.slnx -c Release --no-build --no-restore --filter 'TestCategory!=Integration'`: 75 passed. Nine new schema/bounds/provider-status cases reject hostile text, extra/duplicate fields, malformed output and task-incompatible proposals.
- `scripts/test-persistence.sh`: 29 passed (1 migration, 23 infrastructure, 2 API, 3 after PostgreSQL restart). New test proves disabled provider not invoked, two concurrent per-profile reservations only one call, duplicate requests replay status without calling, global cap, human review, sanitized typed facts, rejected hostile output, bounded timeout and deterministic independent closure. No extra contact reservation. Test uses earlier virtual calendar to isolate existing policy-counter tests.
- Formatting completed; browser/Temporal full regression will be rerun in the next milestone. No external agent or raw PII, no actual tool execution, no paid calls.
