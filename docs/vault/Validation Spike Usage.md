---
status: developed
status_date: 2026-12-05
---
# Validation Spike Usage

Remaining architecture proofs; fixture applications only. Builds on
[[Browser Runtime Spike Usage]] and [[Podman Spike Usage]].

## Run

Use the existing per-user `myshell-spike` machine, .NET 10.0.404, Node and Chrome.
From `M:/MyShell`:

```powershell
dotnet publish spikes/Event.Widget -c Release -o artifacts/event-publish
dotnet publish spikes/Grpc.Probe -c Release -o artifacts/grpc-probe
dotnet test spikes/Ecosystem.Spikes.Tests --settings coverage.runsettings --collect:"XPlat Code Coverage" --results-directory TestResults/remaining-gates
dotnet test spikes/Browser.Runtime.Tests --filter FullyQualifiedName~PublicOriginBrowserHonoursLocalNetworkPermission
```

The browser proof also requires the built shell assets; run `npm ci` and
`npm run build` in `spikes/Browser.Shell` after shell changes. The browser tests
reuse one already-trusted ASP.NET development certificate for `*.dev.localhost`;
they create no certificates and never modify trust.

## Verified so far

- Real Podman widgets and JetStream: installed stopped consumers catch up.
- Broker replacement preserves accepted events; producer replacement preserves SQLite outbox entries during an outage.
- Repeated delivery across the commit-before-ack crash window applies one business effect.
- Removing one consumer releases its exclusive backlog; a peer retains and processes its own facts.
- Complete folder releases copy/import/start unattended; partial, malformed and hash-invalid input stays inactive.
- Replacement preserves SQLite data and peer availability. A genuinely unhealthy candidate triggers rollback; the current and previous working releases remain intact.
- Repeated scans skip already-activated releases. Malformed metadata cannot terminate discovery.
- One gRPC contract works from Windows through a published port and from a separate Linux container. Deadlines/cancellation prevent delayed effects; stopped-target commands do not execute after restart.
- A full event stream rejects new facts, preserves existing consumers' backlog and leaves the producer's outbox entry pending.
- Actual public-origin Chrome context: denied access leaves feedback and a usable shell; granted access embeds/uses both local widgets; revoked access blocks further runtime requests.

Verified 2026-12-05: all seven integrated event/installation/gRPC/storage-limit
scenarios pass together. The browser suite passes
16 .NET cases, including three real Chrome scenarios; five isolated shell UI
checks and the TypeScript build pass. Explicit connection-liveness/reconnect
settings resolved the intermittent Windows broker-recovery failure; the focused
regression and complete suite both pass. See the acceptance spec for evidence.

Review correction: these results do not prove runtime request-abort propagation,
failure-injected cleanup, Desktop independence or widget-declared contributions.
See [[Spike Evidence Review]] for retained evidence and partial criteria.

## Limits

- NATS 2.12.0, NATS.Net 3.4.1 and SQLite 10.0.15 are POC pins.
- Interest retention requires consumers registered before publication. The proof uses a 4 MiB stream with reject-new limits, not silent backlog eviction.
- Consumer retirement currently uses the broker's public administration interface; full uninstall orchestration is not implemented.
- Folder completion is `release.json` published last beside `image.tar`, with SHA-256 validation before/after local copying.
- Immediate activation is for idle fixtures. Agent restart reconciliation, active-work policy, production identity/TLS, startup at logon and capacity sizing remain implementation work.
- gRPC network proof uses loopback plus a Podman network on this PC; it does not prove a second physical server or production TLS.
- Public browser proof loads a genuine public HTTPS document, then injects the built shell bundle locally. Chrome permission decisions are automated through its test API; no production remote shell is deployed and the native permission-prompt UX is not assessed.
- Unique test containers, volumes, networks and image tags are removed; base images and diagnostic files remain.

[Acceptance criteria and evidence](../features/remaining-stack-validation.md)

[[Events and Commands]] · [[Widget Distribution]] · [[Stack Validation POC]] · [[Usage Index]]
