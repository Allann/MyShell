---
status: developed
status_date: 2026-12-05
---
# Browser Runtime Spike Usage

Local browser/runtime proof: C# + YARP, React/TypeScript, and two real Podman
widgets. These are test fixtures, not calendar or organisation business features.

## Run

Use .NET SDK 10.0.404, Node 24.18.0, installed Chrome, and the running per-user
`myshell-spike` Podman machine; see [[Podman Spike Usage]]. From `M:/MyShell`:

```powershell
dotnet publish spikes/Podman.Widget -c Release -o artifacts/widget-publish
Push-Location spikes/Browser.Shell
npm ci
npm run build
npx playwright test --config playwright.ui.config.ts
Pop-Location
dotnet test spikes/Browser.Runtime.Tests --settings coverage.runsettings --collect:"XPlat Code Coverage" --results-directory TestResults/browser-runtime
```

The test reuses an already-trusted ASP.NET development certificate covering
`*.dev.localhost`. It creates no certificate and changes no trust. Only its
exported PFX copy is deleted afterward. HTTPS error bypasses are disabled.
The fixture closes its browser/runtime and removes its own containers and image
tag. It retains the Podman machine and cached base image.

~~Approve a temporary certificate on every run.~~ Superseded by the owner's
single trusted development-certificate choice, 2026-12-05.

## Expected behavior

- Start Calendar and Organisation: each embeds its own page on a separate HTTPS origin.
- Save a marker inside either widget; stop Calendar and Organisation stays usable.
- Calendar commands disable while stopped; direct commands return 409 without queuing.
- A dispatched command that times out returns 504 with an unknown-outcome warning; it may still commit. Check state before retrying.
- Restart Calendar: its saved marker remains; the rejected command has not run.
- Widget frames cannot read shell/sibling DOM or control the runtime across origins.

The automated scenario performs these actions. A successful run saves
`spikes/Browser.Shell/test-results/local/browser-shell.png`, or the selected
`POC_EVIDENCE_DIR/local/browser-shell.png` when archiving a run.

## Evidence and limits

Verified on 2026-12-05: three real Chrome/HTTPS scenarios and five isolated shell UI
checks pass. TypeScript/Vite build passes. Runtime HTTP/lifecycle checks and native
Podman tests also pass; detailed evidence is in the [acceptance spec](../features/browser-runtime-feasibility.md).

Latest retained run: [[Spike Evidence Review]]. Some original acceptance criteria
remain partial; passing tests do not imply those unverified guarantees.

- One local HTTPS port routes `shell.dev.localhost`, `calendar.dev.localhost`, and `org.dev.localhost` through YARP.
- Current availability checks launch Podman CLI processes; this is a correctness proof, not a performance result.
- Bearer session bootstrap and fixture read/write APIs are not production identity design.
- The UI uses fixed controls, not widget-declared contributions. Runtime request-abort propagation is unverified; native subprocess cancellation is a separate check.
- Browser fixtures keep state across stop/start only; volume replacement is proved separately by the native spike.
- Remote permissions, gRPC, events and release installation now have proof results in [[Validation Spike Usage]]. Production certificate provisioning and startup at logon remain open.
- After failure, inspect test output and owned resources; never prune unrelated containers or trust entries.

[[Browser Shell]] · [[Stack Validation POC]] · [[Widget Availability]] · [[Usage Index]]
