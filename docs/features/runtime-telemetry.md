# Runtime telemetry

Status: Agreed — 2026-12-05. Implementation deferred by the owner ("just document
for now, we'll leave implementation for another time").

## Problem and outcome

A developer running the shell locally cannot see what the runtime is doing, or why
it is slow or stuck. The F5 session exposed both cases: a slow start, and a
shutdown that waited 30 s. The outcome is runtime telemetry, viewed in the
standalone Aspire Dashboard, without adopting Aspire orchestration. This keeps
independent widgets diagnosable as their number grows, advancing the
[Project Goal](../vault/Project%20Goal.md). Decisions and their history:
[Runtime Telemetry](../vault/Runtime%20Telemetry.md).

## Agreed scope

The owner confirmed this summary on 2026-12-05 ("agreed"). It was built from four
answered questions:
- audience: the local developer;
- viewer: the standalone Aspire Dashboard;
- scope: the runtime's own work, end to end;
- data: operational metadata only, switched on by standard `OTEL_*` settings.

Naming was proposed by the implementer and accepted with the summary.

Included:
- OpenTelemetry traces, metrics and correlated logs for the runtime.
- Built-in ASP.NET Core and HttpClient instrumentation, filtered by the data policy.
- Export over OTLP only when `OTEL_EXPORTER_OTLP_ENDPOINT` (and related `OTEL_*`
  settings) is set. There is no default endpoint. `service.name` is
  `myshell-runtime`.
- F5 preparation:
  - starts or reuses one `myshell-telemetry-dev` Aspire Dashboard container on the
    configured Podman connection, with OTLP and the UI on loopback only;
  - writes the endpoint into `debug.env`;
  - prints the dashboard URL and its browser login token. The dashboard keeps its
    login and is never anonymous.
- The dashboard outlives the runtime and keeps nothing after its container is
  removed.

Naming:
- Sources:
  - `ActivitySource` and `Meter` named `MyShell.Runtime`;
  - `MyShell.Runtime.Podman` for Podman commands.
- Span names:
  - start-up and scans: `runtime.start`, with one `runtime.reconcile` child per
    installation; `runtime.tick`;
  - installs: `runtime.install`, with the children `install.verify`,
    `install.cache`, `install.import`, `install.tag`, `install.start`,
    `install.readiness` and `install.manifest`;
  - removal, health, calls and shutdown: `runtime.uninstall`,
    `runtime.health_cycle`, `capability.invoke`, `runtime.shutdown`;
  - Podman: `podman <command>`.
- Attributes:
  - OpenTelemetry semantic conventions where they exist: `container.name`,
    `container.image.name`, `http.request.method`, `http.route` and
    `http.response.status_code`;
  - project-specific, under `myshell.*`: `myshell.widget.id`,
    `myshell.installation.id`, `myshell.tick.trigger` (notification or rescan),
    `myshell.plan.actions`, `myshell.reconcile.outcome` (adopted, recreated,
    uninstalled or failed) and `myshell.podman.exit_code`.
- Metrics:
  - `myshell.installations.in_flight`;
  - `myshell.health.probes.in_flight`;
  - `myshell.health.probe.duration`, in seconds;
  - `myshell.changes.subscribers`.

Data policy (operational metadata only):
- Allowed:
  - widget, installation, container and image ids;
  - the approved folder name;
  - lifecycle states, durations and counts;
  - Podman exit codes with the first line of an error;
  - HTTP method, route template and status.
- Never recorded:
  - the session token, `Authorization` headers or the launch URL fragment;
  - query strings;
  - capability request and response bodies, which are user data;
  - widget page content;
  - container environment values.

Placement: `Runtime.Domain` stays free of telemetry. Instrumentation lives in the
runtime project and the Podman adapter.

Excluded:
- production operation: retention, sampling, alerting or a production collector;
- widget-author telemetry, or passing trace context into widget containers;
- capability payload capture in any mode;
- a developer-tools telemetry panel (developer tools remain the lifecycle view);
- Aspire orchestration (still deferred in
  [Development Workflow](../vault/Development%20Workflow.md)).

## Acceptance criteria

- AC-T1: With no OTLP endpoint configured, the runtime exports nothing and its
  behaviour is unchanged.
- AC-T2: Installing a release produces one trace. It contains `runtime.install`
  with its child steps in order, each carrying the widget and installation ids, and
  a `podman <command>` span with its exit code for every Podman call.
- AC-T3: Start-up reconciliation produces `runtime.start` with one
  `runtime.reconcile` span per installation. Each records its outcome: adopted,
  recreated, uninstalled or failed.
- AC-T4: Each tick records its trigger (notification or rescan) and its number of
  plan actions. Health cycles are spans. The in-flight metrics never exceed
  `RuntimeLimits`.
- AC-T5: Stopping the runtime produces a `runtime.shutdown` span whose duration is
  the time the stop took.
- AC-T6: No exported span, log or metric contains the session token, an
  `Authorization` header, a query string, a capability request or response body,
  or a container environment value. This holds for a real capability call that
  carries all of them.
- AC-T7: F5 preparation starts, or reuses, the dashboard on loopback. It writes
  the endpoint into `debug.env` and prints the dashboard URL and login token. The
  dashboard requires that login.
- AC-T8: Runtime log records carry the current trace and span ids.

## Test boundaries

- AC-T1–T6 and T8:
  - through the real runtime host (`WebApplicationFactory`) with the OpenTelemetry
    in-memory exporter;
  - through the acceptance `RuntimeWorld` with an `ActivityListener`, for
    reconciliation, limits and loop spans;
  - AC-T6 additionally through a real capability call with a body, a query string
    and a token.
- AC-T7: a real-Podman smoke test of the preparation script, using its own
  container name so it never touches the developer's dashboard.
- Packages to add when implementing: `OpenTelemetry.Extensions.Hosting`,
  `OpenTelemetry.Exporter.OpenTelemetryProtocol`,
  `OpenTelemetry.Instrumentation.AspNetCore`, `OpenTelemetry.Instrumentation.Http`,
  and `OpenTelemetry.Exporter.InMemory` for tests.

## Verification

Not started; implementation is deferred. No criterion is verified.

## Usage guide

None yet. A guide will be linked from the [Usage Index](../vault/Usage%20Index.md)
when the feature is developed.
