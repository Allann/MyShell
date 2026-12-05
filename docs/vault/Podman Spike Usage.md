---
status: developed
status_date: 2026-12-05
---
# Podman Spike Usage

Native execution/lifecycle paths are verified. The review adds process-tree
cancellation checks; failure-injected cleanup and Desktop independence remain
unverified. This is a
test harness, not a deployed runtime agent or business widget.

Latest review: 11 native cases pass; source-matched evidence and remaining partial
criteria are recorded in [[Spike Evidence Review]].

## Run

From `M:/MyShell` in PowerShell, with Podman 6.2.0 and SDK 10.0.404 installed:

```powershell
$env:PODMAN_EXE = "$env:LOCALAPPDATA/Programs/Podman/podman.exe"
$env:PODMAN_CONNECTION = "myshell-spike"
& $env:PODMAN_EXE machine list
# If the retained spike machine is stopped:
& $env:PODMAN_EXE machine start myshell-spike
dotnet publish spikes/Podman.Widget/Podman.Widget.csproj -c Release -o artifacts/widget-publish
dotnet test spikes/Podman.Runtime.Tests --settings coverage.runsettings --collect:"XPlat Code Coverage" --results-directory TestResults/verified
```

Start the machine only if it is stopped. Existing per-user install paths and the
spike connection are defaults; the environment variables override them.
The first image build needs registry access. Test artifacts go under `artifacts`
and `TestResults`.

## Proven

- Native C# subprocess execution, failure output, and cancellation.
- Image archive export/removal/import through the dedicated Podman connection.
- Two independently running, non-root HTTP fixtures on loopback ports.
- Stop/start, logs, and peer availability while one fixture is stopped.
- HTTP-written state survives replacement on the same dedicated named volume.
- Test-owned containers, volumes, and image tags are removed in cleanup.

Initial gate measured 43/43 instrumented lines; no scored method above CRAP 30.
The fixture stores a text value; this does not validate SQLite or event delivery.
The Podman machine and base image remain available for subsequent work.

## Limits and recovery

- A stopped endpoint can refuse connections or time out within two seconds.
- CLI commands have a three-minute default limit; cancellation terminates the local CLI process.
- After cancellation, remote operation outcome may need inspection.
- If a test fails, inspect its cleanup output before rerunning; do not prune unrelated resources.
- Browser HTTPS, direct gRPC, broker retention and installation now pass scoped checks in [[Validation Spike Usage]]. Background startup remains untested.

[Acceptance spec and evidence](../features/podman-runtime-feasibility.md)

[[Stack Validation POC]] · [[Container Hosting]] · [[Usage Index]]
