# Private API development

The private ASP.NET Core API is **development-only**, intended for synthetic identities. It exposes profiles and a local synthetic human-review queue. The separate Temporal worker and fictional adapter/mailbox fixtures have no live provider connection. A local dashboard is available when built; there is no document upload or external outbound operation.

## Trust and configuration

The API binds only to IPv4 loopback (127.0.0.1), default port 5080. Alternate Kestrel endpoint configuration is rejected, and requests must originate on loopback with a localhost Host header. No reverse-proxy, LAN or Internet access is supported by this phase; remote deployments will require TLS and separate review. Development exception pages and framework request logging are disabled. Responses are not cacheable.

Use an explicitly provisioned PostgreSQL instance from [PERSISTENCE.md](PERSISTENCE.md), apply reviewed migrations, and load the protected field-encryption keys as described there. The API refuses to listen if the credentials or key ring are missing, the database cannot be reached, or its migration history differs from the API version.

The local authentication method is a high-entropy opaque bearer credential. The API reads token files from a private, operator-controlled Unix directory and stores only SHA-256 digests in its runtime credential store; token comparisons are fixed-time. No cookie, account enrollment, default admin secret, URL token, or public auth endpoint exists. The application operator ID is a stable opaque GUID bound to the credential, not a client-supplied identity or profile ID. The optional distinct service identity has status access only; it cannot read/change profiles, review pending actions or view OpenAPI.

To establish **synthetic local development** credentials once, outside the repository:

```sh
auth_dir="$HOME/.local/share/privacy-pipe-dev/auth"
install -d -m 0700 "$auth_dir"
if [ ! -e "$auth_dir/operator-id" ]; then
  (umask 077; uuidgen > "$auth_dir/operator-id")
fi
if [ ! -e "$auth_dir/operator.token" ]; then
  (umask 077; openssl rand -hex 32 > "$auth_dir/operator.token")
fi
chmod 0600 "$auth_dir/operator-id" "$auth_dir/operator.token"
export PRIVACYPIPE_OPERATOR_ID="$(cat "$auth_dir/operator-id")"
export PRIVACYPIPE_OPERATOR_TOKEN_FILE="$auth_dir/operator.token"
export PRIVACYPIPE_API_PORT=5080
export PRIVACYPIPE_DRY_RUN=true

dotnet run --project src/PrivacyPipe.Api --configuration Release --no-launch-profile
```

Persist the operator GUID; changing it changes the owner scope and prevents access to the previous profiles. Rotate a token by replacing its protected file with a new independent random token and restarting the API; old credentials cease to work after restart. If needed, the optional `PRIVACYPIPE_SERVICE_ID` (distinct GUID) and `PRIVACYPIPE_SERVICE_TOKEN_FILE` (distinct 64-character hexadecimal token in the same kind of private directory) must both be provided. Do not use the same secret for both roles.

For a local status request, pass the protected token through standard input instead of a command-line header containing the literal credential:

```sh
printf 'header = "Authorization: Bearer %s"\n' "$(cat "$PRIVACYPIPE_OPERATOR_TOKEN_FILE")" |
  curl --config - http://127.0.0.1:5080/api/status
```

Do not use verbose request logging, paste credentials in URLs, send them to other services, or commit them. `PRIVACYPIPE_DRY_RUN` is true by default; false or invalid settings fail startup. No route initiates an external action.

## Endpoint contracts

All endpoints require authentication. The API returns JSON and sanitized problem-details errors. Invalid input returns 400; unknown credential 401; wrong role/scope 403; out-of-owner, missing or revoked identifying details 404; version conflicts 409; unavailable protected storage 503. No exception details or identifying values in errors.

| Method and route | Permission | Behavior |
|---|---|---|
| GET /api/status | Operator or service | Product name, dry-run true, outbound false |
| GET /openapi/v1.json | Operator | OpenAPI document; bearer scheme described without credentials |
| POST /api/profiles | Operator | Explicit authorization kind/scope/confirmation and minimal details; returns opaque metadata |
| GET /api/profiles?offset=0&limit=50 | Operator | Own metadata only (including revoked); maximum page size 100 |
| GET /api/profiles/{id} | Operator | Own active profile details |
| PUT /api/profiles/{id} | Operator | Replace details with required optimistic version; authorization cannot be broadened through edit |
| DELETE /api/profiles/{id} | Operator | Logical deletion via immediate revocation; idempotent, preserves metadata |
| GET /api/profiles/{id}/authorization?scope=Discovery | Operator | Check currently authorized scope (204; denied 403); no data or outbound action |
| GET /api/pending-actions?offset=0&limit=50 | Operator | Own active-version notices only; opaque IDs, category, status, expiry and revision |
| GET /api/pending-actions/{id} | Operator | Scoped review detail, assignment, evidence pointer, exact reviewed fictional destination |
| GET /api/pending-actions/{id}/draft | Operator | Redacted current fictional paperwork preview; expired/rejected/revoked drafts unavailable |
| GET /api/profiles/{id}/escalation?organization=fixture-slug | Operator | Neutral verified-recurrence evidence draft, only after escalation-review threshold |
| GET /api/pending-actions/{id}/evidence | Operator | Explicit protected reference read, audited; no document contents/upload or automatic URI access |
| POST /api/pending-actions/{id}/resolve | Operator | Record approve/reject at revision 1; duplicates, expired actions and mismatch return 409; current profile authorization required |

The operator must explicitly attest authorization. Valid scope flags are Discovery (1), Removal (2), Monitoring (4). Revoked profiles cannot be retrieved or edited, and future external actions must independently recheck scope/current authorization. API requests never supply an owner GUID; ownership is derived from authenticated identity. Physical purging and backup reconciliation are explicit protected local operations.

## Synthetic pending-action review

A fictional correlated exceptional reply creates a durable response-review item when the worker handles its inbox event. Explicit local fixture helpers can also request identity verification, access restriction review, paperwork or sensitive-document review. A sensitive approval must include the exact reviewed destination and evidence ID shown in the detail. The approval binds only this review and never sets outbound-disclosure permission. No document is uploaded or transmitted.

The approval commits its ordered inbox event before reporting an opaque `wakeAttempt`. An explicitly connected local synthetic Temporal caller may wake that workflow using the existing `SyntheticWorkflowClient`; the API never contacts Temporal or providers itself. The workflow also rechecks via its durable timer if a wake is missed. Current profile version/scope, stop/pause, all unconsumed review decisions, expiry and fixture destination are rechecked before local resume. An unresolved, expired or rejected item blocks only its own attempt.

## Verification

Run the [documented Release build and unit suite](../README.md#development), then `scripts/test-persistence.sh`. The harness provisions a separate disposable PostgreSQL database and starts real loopback Kestrel instances with generated test credentials. It checks authentication, service boundary, cross-owner isolation, profile validation/version/revocation, OpenAPI and log redaction, and dry-run status. It never contacts a broker.

## Operational dashboard routes

All are operator-only, owner scoped where applicable. GET routes: `/api/dashboard`, `/api/dashboard/cases/{id}`, `/api/ops`, `/api/maintenance`, `/api/audit`, `/api/schedules`, `/api/schedules/sites`, `/api/notifications/settings`, `/api/profiles/purge-capability`. Mutations are explicit POSTs: `/api/ops/pause`, `/api/schedules`, schedule pause operations, `/api/notifications/settings`, `/api/profiles/{id}/export` and `/api/profiles/{id}/purge`. Purge is disabled unless both `PRIVACYPIPE_DELETION_MANIFEST_DIRECTORY` and `PRIVACYPIPE_DELETION_MANIFEST_KEY_FILE` configure independent private storage; API startup verifies synchronization. See [032 decision](decisions/032-dashboard-actions.md) and [recovery runbook](OPS_RECOVERY.md). No live monitoring or messaging is enabled.

## CLI

Build the solution in Release configuration. Set `PRIVACYPIPE_CLI_TOKEN_FILE` to the protected operator token file and `PRIVACYPIPE_API_PORT` to the configured local port (default 5080). Run `dotnet src/PrivacyPipe.Cli/bin/Release/net10.0/PrivacyPipe.Cli.dll <command>`:

- `status`, `overview`, `pending`, `case <case-guid>`: bounded redacted read models.
- `pause`, `resume --confirm`: global pause.
- `discovery <profile-guid> <site-slug> <request-guid> --confirm-fixture`: POST /api/discovery/fixture, reviewed built-in fictional sites only, current owner and scope required, same request ID deduplicates. No capture is supplied by this client; MissingFixture is a valid failure outcome, **not** proof of absence. Never accesses a live source.

JSON stdout and exit code: 0 API request completed (inspect the discovery outcome separately), 2 invalid command/configuration/input, 3 unauthorized, 4 not found, 5 conflict, 6 unavailable/invalid response. No token or raw server error in output.

## MCP (optional, read-only)

Configure the API with all three `PRIVACYPIPE_MCP_ID` (distinct GUID), `PRIVACYPIPE_MCP_TOKEN_FILE` (distinct protected random token), and `PRIVACYPIPE_MCP_PROFILE_ID` (one explicitly authorized profile GUID owned by the operator). Omit all three to disable the credential. Restart on credential/scope changes. The MCP role cannot access operator API routes. `GET /api/mcp/status`, `/api/mcp/cases/{id}`, `/api/mcp/pending` expose only the same redacted projections, scoped to that profile. Revoked profiles disappear from these views.

Run the MCP stdio executable `dotnet src/PrivacyPipe.Mcp/bin/Release/net10.0/PrivacyPipe.Mcp.dll` with only `PRIVACYPIPE_MCP_TOKEN_FILE` and the local port passed in its environment (plus runtime requirements). Use isolated process permissions and do not inherit operator/provider secrets. Tools: `status`, `case_history` (opaque GUID), `pending`. They return structured results with the CLI exit-code semantics and bounded response sizes. There are no mutation tools, arbitrary URI/path inputs, agent process execution, browser tools or provider connection. See [034 decision](decisions/034-mcp.md).
