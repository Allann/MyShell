---
status: discussed
status_date: 2026-12-05
---
# Stack Recommendation

First-shell-scenario stack selected on 2026-12-05: see [[Technology Direction]]. Other entries below remain proposals; Aspire orchestration and direct-process development are deferred until after this slice; see [[Development Workflow]].

Initial device integration is limited to hosting local widgets and installing
approved releases (~~open~~ agreed in [[Browser Shell]]).

| Layer | Proposal | Reason |
| --- | --- | --- |
| Widget backends | C# / .NET 10 LTS, ASP.NET Core | Owner preference; gRPC, transcoding, and static web assets in one process; headless `WebApplicationFactory` tests. |
| Contracts | Protobuf, versioned; `buf breaking` in CI | Language-neutral contracts for [[Third-Party Widgets]]; breaking changes caught before approval. |
| Widget-to-widget calls | gRPC | Candidate in [[Widget Connections]]; same interface locally and remotely. |
| Browser access | Widget UI calls its own backend (gRPC-Web or JSON transcoding); shell uses HTTP/JSON + server-sent events | Separate origins keep browser gRPC limits inside each widget. |
| Durable events | NATS JetStream + per-widget transactional outbox | Durable consumers and replay fit [[Events and Commands]]; small binary for local PCs. |
| Widget storage | SQLite per widget; PostgreSQL where shared-server load requires | Widget-owned data in a persistent volume; see [[Container Hosting]]. |
| Local runtime agent | C# per-user agent initially; folder watcher, container control, availability registry, YARP proxy remain proposed | Owner chose existing Windows identity for the first spike. ~~Windows service initially~~ deferred. |
| Container runtime | Podman preferred for first evaluation; Docker retained as fallback | OCI runtime with native API and Docker API compatibility layer; Windows tooling path must be proved. |
| Shell UI | TypeScript + React + Vite | Widget frames make this low-stakes; broad contributor familiarity. |
| Widget UIs | Any framework; starter template, `postMessage` bridge package, design tokens | Independence with a consistent [[Shell Contributions]] experience. |
| Testing | xUnit + WebApplicationFactory, Testcontainers, Vitest, Playwright | Most tests headless at gRPC interfaces. |
| Dev orchestration | .NET Aspire, development only | Starts widgets, NATS, and shell together; not the production runtime. |

- Proposed: the runtime agent can also host a widget as a plain process for fast development; bears on the open container-requirement question.
- Agreed 2026-12-05: Electron desktop wrapper is the planned slice after the browser-run web shell. ~~Electron (deferred)~~.
- Not proposed: Tauri (deferred), ~~Avalonia~~ (superseded), ecosystem-wide event sourcing, Kubernetes, Dapr (sidecar per widget).
- ~~RabbitMQ replay is less natural and its runtime is heavier locally.~~ Unmeasured comparison; RabbitMQ Streams supports replay. Keep it as an alternative and compare against actual requirements.

## Review and initial concerns

- Overall: coherent candidate stack for a staged POC, not yet a verified combination.
- .NET 10 LTS, ASP.NET Core, Protobuf/gRPC, and a thin TypeScript shell fit the agreed direction.
- NATS: durable consumers alone do not establish the retention rule. Verify stopped consumers survive, uninstall retires only that consumer, and limits do not silently evict its events.
- Podman: ~~preferred by the owner for initial evaluation; not yet selected~~ selected for the first shell scenario on 2026-12-05. The compatibility risk concerns Docker-oriented tooling, not a claim that Podman only partially runs containers.
- Aspire explicitly supports Podman. Its Testcontainers-backed Windows suites document a separate Podman-only limitation; verify pinned versions and the chosen connection path.
- Native access under the selected Windows user now passes. Startup/lifetime still needs proof; a machine-wide service is deferred. The agent need not depend on Docker API emulation.
- YARP: local/public-origin Chrome routing, frame isolation, runtime bearer/origin guards and remote permission enforcement now pass. Production certificates and native gRPC through YARP remain open; direct native gRPC endpoints pass. See [[Validation Spike Usage]].
- SQLite first is reasonable for the POC; PostgreSQL is a separate future deployment choice, not an assumed transparent switch.
- `buf breaking` checks schema compatibility; behavioral compatibility still needs tests.
- Agent roles should have internal seams: release discovery, runtime control, availability, and routing. Do not let Aspire substitute for the runtime behavior being tested.
- Plain-process development hosting remains proposed. Container-specific checks must use the actual candidate runtime.

Sources: [.NET support](https://dotnet.microsoft.com/en-us/platform/support/policy/dotnet-core),
[JetStream retention](https://docs.nats.io/learn/jetstream/retention-policies),
[Podman API](https://docs.podman.io/en/latest/markdown/podman-system-service.1.html),
[Aspire runtime configuration](https://aspire.dev/app-host/configuration/),
[Aspire Windows test constraint](https://github.com/microsoft/aspire/blob/main/docs/ci/azdo-public-pipeline.md),
[YARP gRPC](https://learn.microsoft.com/en-us/aspnet/core/fundamentals/servers/yarp/grpc),
[Buf checks](https://buf.build/docs/breaking/),
[RabbitMQ Streams](https://www.rabbitmq.com/docs/streams).

## Spikes before selection

1. Headless: stop Calendar, publish "location added", restart Calendar, verify it processes the event.
2. Unattended install: release in folder → imported → started → ready, on Podman on a target Windows PC.
3. Browser: shell embeds two widget UIs on separate `*.localhost` origins via YARP; stopping one disables only its contributions.

Native per-user feasibility gate passed on 2026-12-05: see [[Podman Spike Usage]].
All three spikes now pass their scoped feasibility checks. The browser proof
reuses one existing trusted ASP.NET development certificate with `*.dev.localhost`
names; no trust changes. Event retention/recovery, approved releases, genuine
rollback and direct gRPC are verified in [[Validation Spike Usage]].

Recommendation: use this candidate combination for the initial implementation.
The proofs do not supply production identity, service startup, active-work update
policy or a completed widget framework.

Proposed sequencing and minimum prerequisites: [[Stack Validation POC]]. Build
the smallest test harness as part of the spikes; do not first build a complete platform.

[[Technology Direction]] · [[Technology Options]] · [[Architecture Direction]]
