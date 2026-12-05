# Podman runtime feasibility

Status: In progress — 2026-12-05. Native path verified; failure-injected cleanup and Podman Desktop independence remain unverified.

## Problem and agreed scope

Prove that the widget ecosystem can use native Podman from a C# per-user runtime
on Windows before committing to the proposed stack. The owner authorized the
Podman-first spike with “lets proceed” and confirmed the existing Windows user /
per-user agent identity. Machine-wide service accounts are outside this slice.

Use the dedicated `myshell-spike` machine and uniquely named test resources.
Keep Docker, Aspire, Testcontainers, browser integration, and broker behavior
outside this first proof. Pin the SDK to .NET 10.0.404; use xUnit and OpenCover.

## Acceptance criteria

- AC-1: C# can execute native Podman, capture its version/output, report command failures, and cancel bounded execution.
- AC-2: C# can build a tiny fixture image, export it as a release archive, remove the test image, and load the archive again.
- AC-3: The fixture starts on a loopback-published HTTP endpoint, becomes ready, exposes logs, and can be stopped and restarted independently.
- AC-4: State written through the fixture's HTTP interface survives container replacement using the same named volume.
- AC-5: A second widget remains reachable while the first is stopped. The first endpoint becomes unavailable and returns after restart.
- AC-6: Tests clean up only their own containers, volumes, and image tags, including after failures.
- AC-7: The same C# harness runs as a separate per-user process without Podman Desktop providing container lifecycle control.

## Test boundaries

Native Podman CLI invoked by C# and its reported results; real container lifecycle;
fixture HTTP read/write/readiness interfaces; actual named-volume persistence.
No mocks of Podman, direct reads of fixture storage, or Docker fallback.

Work one test/behavior at a time. Initial failures must demonstrate missing
behavior rather than missing tools. Container image creation is test-fixture
setup; it is not a production widget release or installer.

## Verification

Executed on Windows under the owner's existing user with native Podman 6.2.0
and the rootless Linux WSL machine `myshell-spike`.

| Criteria | Evidence |
| --- | --- |
| AC-1 | Native output/failure tests plus explicit launched-parent/child exit assertions after cancellation; pre-cancelled execution and rootless Linux checks. |
| AC-2–AC-5 | Real archive import, HTTP/logs, peer isolation, and volume persistence across replacement. |
| AC-6 — partial | Happy-path cleanup/absence checks pass. Failure partway through resource creation is not injected; assertions in the existing finally block could mask an earlier failure. |
| AC-7 — partial | Native per-user CLI calls are verified. No test establishes Podman Desktop was closed/absent; testhost operation does not establish a deployed per-user agent or its startup policy. |

Supporting `WidgetHttpTests` exercise readiness and state across application
replacement without containers or a browser. The fixture uses a text file to
prove volume persistence; SQLite is not yet tested.

Commands:

```powershell
dotnet publish spikes/Podman.Widget/Podman.Widget.csproj -c Release -o artifacts/widget-publish
dotnet test spikes/Podman.Runtime.Tests --settings coverage.runsettings --collect:"XPlat Code Coverage" --results-directory TestResults/verified
```

Result: 8 passed, 0 failed, 0 skipped. Measured coverage: 43/43 instrumented lines
and 100% reported branches. The `aln-crap` checker scored three instrumented
methods; none exceeded threshold 30. These are historical wrapper coverage
measurements, not evidence of process cleanup, Desktop independence or deployment.
Coverage excludes test assemblies and
generated files, but includes async state machines.

Red steps observed: stubbed CLI version output, missing `/health` (404), missing
`/value` (404), and uncancelled event streaming. Each passed after its implementation.
The stopped endpoint assertion was corrected to allow either refusal or its
two-second timeout; both represent unavailable service through the WSL forwarder.

No spike containers, named volumes, or unique fixture image tags remain. The
dedicated machine is retained running; the pinned ASP.NET base image is cached.
No Windows service or logon/startup behavior, browser HTTPS, gRPC, NATS, SQLite,
folder watcher, or unattended updater has been validated by this gate.

Subsequent regression run, 2026-12-05: 9 native tests pass after adding the widget
web-page check. Local browser HTTPS is verified separately in
[Browser/runtime feasibility](browser-runtime-feasibility.md).

## Usage guide

Review follow-up, 2026-12-05: 11 native cases pass, including explicit process-tree
exit checks and the slow-write fixture regression. See
[dated source-matched evidence](../../TestResults/2026-12-05/review-052025/README.md).
Partial AC-6/AC-7 statuses above remain unchanged by these passing tests.

[Podman Spike Usage](../vault/Podman%20Spike%20Usage.md).
