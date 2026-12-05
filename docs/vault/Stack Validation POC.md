---
status: in-progress
status_date: 2026-12-05
---
# Stack Validation POC

## Purpose and scope

Scoped feasibility proof developed for the spikes in [[Stack Recommendation]].
The candidate combination is ready for initial implementation planning.
The harness supplies minimum infrastructure incrementally; it does not assume a
finished agent, installer, identity system, or widget framework.

Use two deliberately small Organisation/Calendar test widgets, a minimal browser
shell, a C# runtime host, candidate container runtime, and later NATS with durable
storage. These are architectural test fixtures, not completed business features.
Do not import old-project frameworks or build real timesheet/calendar management.

## Read-only environment check

Initial read-only check, 2026-12-05; later implementation evidence appears below.

- ~~Workspace currently contains documentation.~~ It now also contains executable spike fixtures; Git is not initialized.
- .NET SDK 10.0.404 and Node 24.18.0 are installed.
- ~~Podman and Buf were not found on PATH.~~ Initial check, before Podman installation.
- Subsequently installed by the owner: Podman CLI 6.2.0, found in the per-user Programs directory. Buf remains unverified.
- Docker CLI 29.8.1 exists; ~~the configured `desktop-linux` engine is unreachable~~ subsequent check confirmed Linux engine 29.8.1 is reachable after the owner started Docker.
- Native Podman and local Chrome/HTTPS are now verified; production certificate provisioning remains open.

## Proposed stages and acceptance goals

| Stage | Minimum work | Observable pass condition |
| --- | --- | --- |
| 0: Runtime feasibility | Pin tool versions; verify the candidate runtime and selected per-user identity. | Native import, start, readiness, stop, and volume checks pass. Startup/lifetime and early browser smoke remain separate outstanding checks. |
| 1: Browser/runtime/widget slice | Minimal lifecycle interface, capability descriptors, two web UIs, HTTPS routing. | Both UIs embed on separate origins; stopping one disables only affected contributions; commands are rejected while absent and never execute later. |
| 2: Durable event slice | NATS storage, registered durable consumers, widget-owned SQLite state/outbox. | A stopped installed consumer catches up on restart; duplicate delivery has one business effect; broker restart preserves accepted events; uninstall drops only that consumer's backlog. |
| 3: Approved release slice | Folder release descriptor and image archive, complete-release detection, local import, readiness transition. | A fully published release installs unattended; partial/invalid input cannot activate; replacement preserves data and other widgets remain usable. |
| 4: Remote browser check | Remote HTTPS shell connected to the local runtime/widgets. | Same origin/certificate/auth checks pass; permission allowed, denied, and revoked produce the documented behavior. |

Stage 0 should include an early HTTPS/embedding smoke check to expose browser
blockers promptly. Final stack selection requires the real container and browser
paths; an in-process test or Aspire dashboard alone cannot prove them.

The initial consumer must already be installed/registered before being stopped.
Stopping preserves its identity; uninstall retires it. Broker retention and
consumer cleanup must implement [[Events and Commands]], including other
consumers retaining their own backlogs. Reinstallation/bootstrap is a separate
decision, not implicit recovery of a deleted backlog.

## Proposed test boundaries

- Widget public gRPC interfaces for commands and independently observed results.
- Runtime public lifecycle/availability interface for start, stop, and readiness.
- Published release folder to runtime installation result for distribution.
- Broker plus actual widget processes for stopped-consumer delivery and persistence.
- Browser UI and origins for contributions, isolation, and permission handling.

## Podman-first feasibility gate

Owner preference: evaluate Podman first; Docker is available as a fallback, not
evidence that Podman works. Native per-user gate passed on 2026-12-05; see
[[Podman Spike Usage]]. The owner selected the existing Windows user/per-user
agent model. A machine-wide service identity is deferred.

~~Require the first spike to prove a Windows service account.~~ Superseded for
this first spike by the owner's per-user agent choice. Foreground testhost/native
CLI operation is verified; unattended startup and logged-out operation are not.

- Keep the first runtime check independent of Aspire and Testcontainers.
- Exercise image archive import, container creation, start/stop, readiness, logs, network endpoint publication, and volume persistence using native Podman CLI/API.
- Verify the selected per-user identity now; startup/lifetime checks remain a later gate. Machine-wide service access is no longer a prerequisite for this slice.
- Verify C# tests can drive that path with reliable cleanup. Then assess Testcontainers/Aspire integration separately.
- If optional tooling fails, evaluate a scoped test-harness alternative before changing runtime. If the required Windows agent/lifecycle path fails, revisit runtime choice or agent placement.
- Do not implement automatic Docker fallback or claim support for both runtimes during this gate.

Podman exposes both a native API and a Docker compatibility API; clients need not
use the latter. Aspire lists Podman as a supported runtime, while its Windows
Testcontainers-backed test configuration records a Podman-only constraint.
[Podman API](https://docs.podman.io/en/latest/markdown/podman-system-service.1.html),
[Aspire configuration](https://aspire.dev/app-host/configuration/),
[Aspire test constraint](https://github.com/microsoft/aspire/blob/main/docs/ci/azdo-public-pipeline.md).

The owner authorized the native/browser slices and then the remaining gates.
Acceptance criteria and evidence are recorded in `docs/features`. Production
features still require discovery and agreed acceptance criteria before coding.

## Scope controls

- Treat stack versions as experimental pins, not ecosystem-wide commitments.
- Start the C# host in the foreground for diagnostics, then explicitly test the service identity/lifetime path.
- Aspire may orchestrate development dependencies but must not own a widget lifecycle that the agent is supposed to prove.
- Defer PostgreSQL, general device access, full contributor SDK, polished UI, production installer, HA broker, and second-runtime support.
- Use a minimal authenticated runtime interface and origin restrictions; no raw container API in the browser.
- Stop and revise choices when a spike disproves an assumption; do not compensate by expanding the platform.

~~No spike, application build, container test, or browser test has run.~~
Native per-user gate now passes: 9 tests including archive import, cancellation,
rootless Linux, real lifecycle, peer availability, persistence, and cleanup.
Stage 1 now passes locally in Chrome: separate trusted HTTPS widget origins,
authenticated runtime control, independent availability, immediate command
rejection, and frame isolation. See [[Browser Runtime Spike Usage]]. Service
startup remains unverified. Stages 2–4 now pass their scoped checks: real event/
SQLite outbox recovery, retention limits/consumer retirement, approved-folder
installation and genuine readiness rollback, plus public-origin Chrome permission
enforcement. The same gRPC contract also works over Windows-published and Linux
container-network endpoints. See [[Validation Spike Usage]].

The main paths pass; review identified partial criteria for runtime request-abort
propagation, failure-injected cleanup and Desktop independence. The shell proof
gates fixed controls, not widget-declared contributions. Dispatched-command
timeouts report an unknown outcome. See [[Spike Evidence Review]].
Production identity/certificates, agent
startup/restart reconciliation, active-work update policy, physical remote-server
testing and capacity sizing remain implementation work. Native gRPC through YARP
is untested; the current native gRPC proof connects directly to widget endpoints.

[[Architecture Direction]] · [[Browser Shell]] · [[Container Hosting]] · [[Widget Availability]] · [[Development Workflow]]
