---
status: agreed
status_date: 2026-12-05
---
# Runtime Telemetry

OpenTelemetry instrumentation of the runtime, so a developer can see what it is
doing and why it is slow or stuck. This advances [[Project Goal]]: independent
widgets stay diagnosable as their number grows. It is separate from adopting
Aspire orchestration, which stays deferred in [[Development Workflow]].

## Decisions

- 2026-12-05, purpose (owner chose a). The audience is the local developer. The
  telemetry answers "what is the runtime doing, and why is it slow or stuck?"
  across install, import, readiness, reconciliation, the health cycle, capability
  calls and shutdown. Production operation (retention, sampling, alerting) and
  widget-author telemetry (trace context passed into widgets) are out of scope
  for now.
- 2026-12-05, viewer (owner chose a). The standalone Aspire Dashboard runs as a
  single Podman container. The runtime sends OTLP only when an endpoint is
  configured, and sends nothing otherwise. F5 preparation starts the dashboard and
  sets the endpoint. Console-only output and a developer-tools panel were
  considered and not chosen; developer tools stay the lifecycle view.
- 2026-12-05, first increment's scope (owner chose a): the runtime's own work, end
  to end. Spans cover start-up reconciliation (a child per installation, recording
  adopt, recreate or uninstall), each tick (trigger and action count), each install
  (verify, cache, load, tag, start, readiness, manifest), withdraw and uninstall,
  the health cycle, capability calls, shutdown, and each Podman command (command
  and exit code). Built-in ASP.NET Core and HttpClient spans are included. Existing
  logs are correlated with traces. Metrics cover work in flight against
  `RuntimeLimits`, probe duration and change-feed subscribers.
- 2026-12-05, data policy (owner chose a): operational metadata only.
  - Allowed: widget, installation, container and image ids; folder name; lifecycle
    states; durations and counts; Podman exit codes with the first line of an error;
    HTTP method, route template and status.
  - Never allowed:
    - the session token, `Authorization` headers or the launch URL fragment;
    - query strings;
    - capability request and response bodies (user data);
    - widget page content;
    - container environment values.
  - Built-in HTTP spans are filtered to match, and a test checks that a traced
    capability call carries none of the forbidden data.
- 2026-12-05, activation and dashboard (owner chose a).
  - Telemetry is on only when the standard `OTEL_EXPORTER_OTLP_ENDPOINT` (and related
    `OTEL_*` variables) is set; there is no default endpoint.
  - `service.name` is `myshell-runtime`.
  - F5 preparation starts or reuses one `myshell-telemetry-dev` Aspire Dashboard
    container on the configured connection, with OTLP and UI on loopback only.
    It writes the endpoint into `debug.env` and prints the dashboard URL.
  - The dashboard keeps its browser login token; it is not anonymous.
  - The dashboard outlives the runtime and keeps nothing after its container is
    removed.

## Status

~~Discussed; open questions remain.~~ Agreed 2026-12-05. Implementation is deferred:
nothing is built yet.

## Open questions

- None. The owner agreed the full feature on 2026-12-05, including the proposed
  naming, and deferred implementation. The specification and acceptance criteria
  are in the [feature agreement](../features/runtime-telemetry.md).

[[Development Workflow]] · [[First Shell Hardening]] · [[Backend Engineering Standards]]
