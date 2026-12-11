# Public readiness and release boundaries

PrivacyPipe's source license is Apache-2.0, expressly approved by the owner. The project is a locally tested development candidate using fictional data. The **real-world removal service is not yet implemented or validated**. No production account, actual personal data, third-party contact or automated live operation is part of these tests.

## Community source gate

| Check | Evidence / status |
|---|---|
| Project license and attribution | [LICENSE](../LICENSE), [NOTICE](../NOTICE), owner approval. |
| Contributor path | [CONTRIBUTING.md](../CONTRIBUTING.md), [fixture adapter guide](ADAPTERS.md), two runnable contributor example tests passed. |
| Private reporting and sanitized public issue forms | [Security reporting](../SECURITY.md), issue and PR templates. Private channel activation requires maintainer setup and verification before public issue intake and release. |
| CI definition | [Read-only synthetic CI](../.github/workflows/ci.yml), local gate scripts. Local CI-equivalent gates passed; hosted workflow is unrun, no remote repository exists. |
| Public sharing and author identity | Awaiting explicit repository/publication approval and review of all source, history, author metadata and notices. No personal data or real credentials should ever be published. |

## Threat model review

| Threat | Existing fixture controls | Remaining real-world gate |
|---|---|---|
| Unauthorized access or cross-profile reads | Loopback API, distinct service/MCP credentials, owner/scope/version checks, revocation; anonymous shell contains no profile data | Production network/TLS and access architecture review; real multi-user hosting not supported |
| Sensitive storage or backup exposure | Protected credential/key files, AEAD field/evidence/archive protection, independent deletion markers, confirmed purge, tested restore | Operator key custody/rotation, routine encrypted backup and production restore exercise |
| Unauthorized sends, duplicate action, uncertain delivery or out-of-date consent | Central policy/dedup, dry-run only, durable synthetic attempts, review queue, version/current scope and pause checks | Supported real provider integration and separately approved real payload/destination, provider-side uncertainty and revocation |
| Untrusted content, browser challenges or prompt injection | Typed offline fixtures, failure classification, no live browser/network/agent execution, read-only single-profile MCP | Real source provenance and current permitted channel review; narrow production worker isolation; no challenge bypass |
| Public issue/report leaks | Sanitized maintenance preview, minimized notices, supplemental candidate/history scan, issue templates and human review | Maintainer private reporting channel; final pre-publication source/history/metadata review |
| Dependency or image compromise | Locked packages, pinned image digests, public dependency audits, deterministic artifact checks | Actual third-party attribution/SBOM and full OS/container vulnerability review; signed public release provenance |

The API and standard worker's Linux fixture container uses host networking solely to preserve localhost service connections. It is not a hardened production network boundary. The optional browser is network-none and intentionally not designed for untrusted websites. Do not add routes to real networks or disable authentication/security controls to make a test pass. No automatic runtime code changes or agent deployment.

## Release and live pilot gates

The [local release runbook](RELEASE.md) documents install/update/rollback and observed costs. [Verification through 035](verification/035-release.md) records 149 distinct passing local tests and the fixture packaging/recovery results. [036 final verification](verification/036-public-readiness.md) records 151 distinct passing tests and the final community/package gates. These checks are not evidence of real-world removal, universal legal coverage, regulatory compliance or production readiness.

A **public source repository** needs owner approval and a review of author identities/history and contents before any push. On an approved repository, verify the repository settings, private reporting channel and actual hosted CI before accepting community issues or releasing. A **public binary/container release** additionally needs the [third-party attribution, SBOM and image security review](THIRD_PARTY.md), trusted release provenance, version/notes and human approval. There is no automatic publishing workflow. All public sharing is opt-in and reviewed.

A **live pilot** remains separately blocked by missing supported Microsoft delegated identity/Graph client and concrete real broker procedures/adapters, provider authorization, exact permitted destinations and payload, production retention/recovery and least privilege, and explicit limited operator approval. See [pilot gate](PILOT_GATE.md). Do not infer permission for real data or contact from a synthetic pass or an open-source license. No guarantee of removal or legal coverage is made.
