# Remaining stack validation

Status: Developed — 2026-12-05. Scoped feasibility proof, not production delivery.

Owner authorization: “prove these as well so we can start on the initial implement”.
This authorizes the remaining gates already described in Stack Validation POC;
it does not select production package, identity, or activation policies.

## Public test boundaries

Actual widget HTTP interfaces and independently observed state, real broker and
widget containers, approved release folder to runtime installation/health result,
and real browser origins/permissions. Continue test-first, one behavior at a time.

## Acceptance criteria

- EV-1: An installed consumer stopped before publication receives accepted facts after restart.
- EV-2: Redelivery after committing state has one business effect, including process replacement with the same SQLite volume.
- EV-3: Broker replacement with the same volume preserves accepted events. A widget transaction/outbox survives broker outage and subsequently publishes.
- EV-4: Uninstall deletes only the retired consumer/backlog; another stopped consumer still receives its facts. No command is queued.
- IN-1: A complete approved release is discovered, copied locally, image-imported and started without a user action.
- IN-2: Partial or invalid releases cannot activate. Only configured widget identities and validated local files are eligible.
- IN-3: Replacing a release preserves widget data and peer availability. Failed readiness keeps/restores the previous working release.
- BR-1: A genuine public HTTPS browser origin reaches the local authenticated runtime and embeds distinct widget origins with ordinary TLS validation.
- BR-2: Browser local-network permission allowed, denied and revoked produce usable shell feedback; denied requests cannot control widgets.
- BR-3: Cross-origin runtime access allows only the configured shell origin and credential; frames do not acquire shell authority.
- GR-1: One generated Protobuf contract works from a Windows client through a published endpoint and a separate Linux caller container over the widget network.
- GR-2: A stopped target fails within the caller's deadline; restart does not apply its rejected command. Server cancellation prevents a delayed command from committing after the deadline.

The owner authorized completing these final gRPC checks by saying “continue”
after the remaining-gates summary. Test at generated client interfaces and
independently observed widget state. Cleartext HTTP/2 is limited to isolated POC
loopback/container-network transport; production TLS and identities remain open.

## Proof choices and limits

Use isolated fixture data, unique Podman resources and external named volumes.
Interest-based JetStream retention, explicit acknowledgements and a SQLite
inbox/outbox are test candidates. Storage exhaustion must reject new publication
rather than silently evict backlog. No unlimited-retention production capacity claim.

For installation, publish a descriptor last as the completion marker; validate
the copied image archive hash before import. Activate idle fixtures immediately,
keep a previous release, and roll back on failed readiness. These are POC choices;
active-work activation policy remains open.

Remote browser proof requires an actual public-network security context; a
localhost substitution or browser permission override alone is insufficient.
Any test-only bootstrap or automated permission decision must be named in evidence.

Certificate decision, 2026-12-05: the owner requested one trusted development
certificate. Reuse the existing ASP.NET certificate and `*.dev.localhost` names;
no certificate creation or trust changes in the fixtures.

## Evidence

| Criteria | Passing evidence |
| --- | --- |
| EV-1–4 | `DurableEventTests`: real widget/broker replacement, persisted outbox, commit-before-ack redelivery, filtered consumer retirement and peer catch-up. `EventHttpTests` independently covers HTTP results with a real broker. |
| Storage pressure | `RetentionLimitTests`: fill the stream, reject further publication, retain existing backlog and a producer's pending outbox. Removing one consumer does not delete the peer's backlog. |
| IN-1–3 | `ReleaseTests`: partial/malformed/hash-invalid input, local copy, actual archive import, version replacement, preserved SQLite state/peer health, repeated scans, genuinely unhealthy release rollback and retained previous container. |
| BR-1–3 | `PublicOriginBrowserHonoursLocalNetworkPermission` runs `remote.spec.ts`: real public HTTPS document/network classification, built shell bundle, actual local TLS endpoints, authenticated CORS, iframe isolation, permission denied/granted/revoked. |
| GR-1–2 | `GrpcContainerTests`: Windows and Linux-container callers use the same generated contract; unavailable/deadline calls do not commit later. `GrpcHttpTests` also covers explicit cancellation over real Kestrel HTTP/2. |

Executed results:

- `TestResults/ecosystem-verified/ecosystem-verified.trx`: all seven integrated ecosystem scenarios pass together, none skipped.
- The focused Windows broker-reconnect regression also passes in `TestResults/reconnect`.
- `TestResults/browser-dev-cert/browser-dev-cert.trx`: all 15 .NET cases pass, including certificate reuse and two wrappers running three real Chrome scenarios.
- Four isolated shell UI checks pass, including connection-loss/recovery feedback; TypeScript/Vite build passes.
- OpenCover/CRAP checks pass at threshold 30. Child container/CLI probe execution is functionally tested, not included in the parent process's coverage.

Red steps included absent outbox/lifecycle interfaces, missing gRPC mapping,
stale connection feedback, malformed-release termination, and the stricter
rollback assertion. That assertion exposed two defects: old-version rescans and
a supposedly broken image whose port was overwritten by its Containerfile.
The corrected test verifies the image configuration and a genuine readiness
failure before accepting rollback.

A combined run also exposed intermittent Windows-to-broker recovery. The fixture
now specifies connection pings, missed-ping limits and reconnect backoff instead
of relying on long defaults; both the focused recovery test and the complete
seven-scenario run pass. These are proof settings, not production tuning.

Browser harness limit: it loads `https://example.com` normally, verifies a public
peer and secure transport, then injects the local built shell bundle. It sends no
fixture credential to the public document server. Test APIs choose Chrome's
permission states; this proves enforcement, not native prompt interaction or a
deployed remote product. Certificate/trust stores remain unchanged.

gRPC uses cleartext HTTP/2 on isolated loopback/container-network endpoints. A
second physical server, production TLS/identity, native gRPC through YARP, agent
startup/restart reconciliation, active-work update policy and production capacity
remain outside this proof.

[Validation Spike Usage](../vault/Validation%20Spike%20Usage.md).
