---
status: in-progress
status_date: 2026-12-05
---
# Shell Usage

The first real shell hosts independently installed widget views and commands.
The real Chrome empty → install → calculate → remove flow passes; final hardening
is still in progress. This guide uses production projects, not spike applications.

The instructions below describe the current baseline. Its shared calculator state
is superseded by the agreed stateless direction and is awaiting refactoring;
passing baseline tests do not establish the revised design. See
[[First Shell Hardening]] and [[Backend Engineering Standards]].

## Prerequisites and build

Use Windows, pinned .NET SDK 10.0.404, Node/npm, Chrome, the running Podman
`myshell-spike` connection, and the existing trusted ASP.NET development certificate
covering `*.dev.localhost`. Tests never change certificate trust.

## Run with VS Code F5

Install/enable Microsoft's **C#** extension (recommended by this workspace).
To run every widget together, use the **Default scenario** launch entry: see
[[Default Scenario Usage]]. ~~Open the MyShell repository, choose **Run and Debug → First shell scenario**, then press
**F5**.~~ Corrected 2026-12-11: there is no First shell scenario launch entry. To run
the first shell scenario alone, run its preparation script, then start the runtime
with `artifacts/first-shell/debug.env`. The pre-launch task builds the runtime and shell, publishes the calculator,
builds/exports its real Podman image and generates a fresh local session credential.
The runtime prints an opt-in launch URL for VS Code to open in your default browser;
use Chrome for the verified browser setup. Normal runs do not print the credential.

On the first run the shell is empty. In the VS Code terminal, install the prepared
calculator while the shell runs:

```powershell
Copy-Item -LiteralPath 'artifacts/first-shell/releases/calculator' -Destination 'artifacts/first-shell/approved' -Recurse
```

To complete the scenario and uninstall before stopping the debugger:

```powershell
Remove-Item -LiteralPath 'artifacts/first-shell/approved/calculator' -Recurse
```

Wait for cleanup in dev tools, then stop debugging. The task preserves existing
approved-folder contents, so later launches need not start empty. A changed build
is prepared outside that folder; remove the old release before copying a new one.
This debugs the runtime; the calculator still runs in a container. Aspire and
direct-process widget debugging remain deferred.

Configuration: [launch.json](../../.vscode/launch.json),
[tasks.json](../../.vscode/tasks.json),
[preparation script](../../scripts/Prepare-FirstShellScenario.ps1).
Generated credentials live under ignored `artifacts/first-shell/debug.env`.
The preparation task and launch URL/authentication were smoke-tested; an actual
VS Code debugger keypress was not automated. See the feature verification record.

## Manual build

From `M:/MyShell` in PowerShell:

```powershell
dotnet build src/Runtime/Runtime
dotnet publish src/Calculator/Calculator.Ui -c Release -o artifacts/calculator
Push-Location src/Platform/Shell
npm ci
npm run build
Pop-Location
```

## Start the empty shell

```powershell
$sessionToken = [Guid]::NewGuid().ToString('N')
Write-Host "Open https://shell.dev.localhost:7443/#token=$sessionToken"
dotnet run --project src/Runtime/Runtime --no-build -- `
  --Shell:Origin https://shell.dev.localhost:7443 --Shell:Port 7443 `
  --Shell:Token $sessionToken --Shell:ApprovedFolder "$PWD/artifacts/approved" `
  --Shell:CacheFolder "$PWD/artifacts/cache" --Shell:StaticFiles "$PWD/src/Platform/Shell/dist" `
  --Shell:Connection myshell-spike
```

`--Shell:Connection` is required: the runtime has no default Podman connection
and refuses to start without it. It also refuses a missing token, a non-absolute
origin, an invalid port or prefix, and names the setting at fault (verified
2026-12-05). F5 preparation writes `Shell__Connection` into `debug.env`; pass
`-Connection` to the preparation script to use another connection.

Open the printed URL in Chrome. The fragment supplies a session credential, is
removed from the URL and stays in that browser session. Expect **No widgets
installed**. Only one runtime should use the default `myshell-local` resource
prefix; tests use unique prefixes and folders.

## Publish and use the calculator

Releases use the versioned `Widget.Contracts` format (contract version 1). The
release embeds the widget's own manifest unchanged: identity, views with their
commands, and backend capabilities. Beside it, the release declares the image, its
SHA-256 and `hosting`: container port, health path and manifest path, which only the
runtime uses. `--export-declaration` writes the widget's manifest and hosting.
Verified end to end on 2026-12-05.

In another PowerShell at the repository root:

```powershell
$podmanExecutable = Join-Path $env:LOCALAPPDATA 'Programs/Podman/podman.exe'
$image = 'localhost/myshell-calculator-demo:1.0.0'
dotnet publish src/Calculator/Calculator.Ui/Calculator.csproj -c Release -o artifacts/calculator
& $podmanExecutable --connection myshell-spike build --tag $image --file "$PWD/src/Calculator/Calculator.Ui/Containerfile" "$PWD"
$releaseFolder = Join-Path $PWD 'artifacts/approved/calculator'
New-Item -ItemType Directory -Path $releaseFolder -Force
& $podmanExecutable --connection myshell-spike save --output "$releaseFolder/image.tar" $image
dotnet artifacts/calculator/Calculator.dll --export-declaration "$PWD/artifacts/calculator-declaration.json"
$declaration = Get-Content "$PWD/artifacts/calculator-declaration.json" -Raw | ConvertFrom-Json
$release = [ordered]@{
  contractVersion = $declaration.contractVersion
  manifest = $declaration.manifest
  hosting = $declaration.hosting
  image = $image
  sha256 = (Get-FileHash "$releaseFolder/image.tar" -Algorithm SHA256).Hash
}
$release | ConvertTo-Json -Depth 10 | Set-Content -LiteralPath "$releaseFolder/release.json"
```

Publish `release.json` last. Its embedded manifest must match the `/widget.json` the running widget serves; the archive hash is checked before and after local copy.
Placement in this admin-approved folder authorizes installation; there is no id
allow-list. The runtime imports an owned image tag and automatically starts a
container. The source build-image tag remains the publisher's responsibility.

Expect Starting/Importing, then an enabled **Calculator** sidebar entry within
60 seconds with Podman running. Each installation gets an opaque id such as
`i3f9c…` (16 hex digits). The id names its container `{prefix}-{id}` and its owned
image tag `localhost/{prefix}-{id}:installed`, and it gives the widget its origin
`https://{id}.dev.localhost:7443`. The widget id appears in none of these. Verified
2026-12-05. Select it and press `2`, `+`, `3`, `=`: display
**5**. ~~**Clear calculator** in the shell and **C** in the keypad reset the same
backend memory.~~ Division by zero shows an error; **C** recovers. No expressions
or disk persistence.

Verified 2026-12-05 (standalone): keypad state lives in each open calculator
page, so two views are independent. The page calls the stateless
`POST /api/evaluate`. **Clear calculator** reaches the open view through the
shell→frame bridge and is acknowledged; undeclared commands are rejected. Both sides
use the [[Widget SDK]]. Building the calculator builds the SDK and bundles it into
`wwwroot/sdk/`, so Node.js and npm are needed to build the calculator. The
runtime starts each widget container with the shell origin it may accept commands
from. Backend capabilities, such as `evaluate`, can be invoked through the
authenticated runtime at `POST /api/widgets/{id}/capabilities/{capability}`. They
return 409 while the widget is unavailable and 504 (outcome unknown) on timeout,
and are never retried. Checks:
`npm run test:unit` and `npx playwright test --config calculator.playwright.config.ts`
in `src/Platform/Shell`; `dotnet test tests/Calculator/Calculator.Tests`.

## Forms in widgets

A widget page can use an ordinary HTML form with a submit button, in both the Classic and spatial layouts.
Verified 2026-12-25 by `tests/Platform/Shell/forms.spec.ts`; see [[Security and Isolation]] for what widget frames may do.

## Developer tools

**Developer tools** toggles details and timestamped interactions. **Pop out**
replaces the sidebar with a window you can move to another monitor; **Dock**
returns it. Closing hides tools; reopening docks them. Refresh restores open
tools docked. They are available in every build.

While tools are open, hover or keyboard-focus a small **?** beside a sidebar
entry, command or frame heading to see identity, kind, origin, version and state.
Other controls remain clickable. The shell cannot inspect inside widget frames.

### Events

For [event delivery](../features/event-delivery.md) (AC-14):
- Each widget that declares events lists what it **Publishes** and what it
  **Consumes**, by source.
- **Broker** shows the runtime's provisioning:
  - **Provisioned**;
  - **Pending**: an apply failed and is retried at the next rescan;
  - **Not started**: no widget declares events.

  Provisioning covers every widget at once, so all of them show the same state.
- **Events** lists the most recent events the runtime has seen on the broker,
  newest first: time, source widget, type, sequence and id.
  - Payloads are never shown; the runtime never passes them to the shell.
  - The runtime keeps the last 200 in memory, so the list starts empty after a
    restart, and events published while it was stopped don't appear.
  - An event resent after a crash appears once.

The runtime side of this is covered by automated tests: Podman, the registry and
the scenarios. The panel is covered by shell unit tests and a type-check. Its
Playwright spec is written but has not run on this machine, because the Chrome
channel isn't installed.

## Remove and recover

To uninstall this sample, delete its entire release folder:

```powershell
Remove-Item -LiteralPath $releaseFolder -Recurse
```

Entries disappear within seven seconds with SSE connected, or twelve on fallback
polling. An active removed view returns home. Container/image-tag cleanup follows;
dev tools retain its progress and outcome. Delete the release before stopping the
runtime when following this walkthrough.

- Missing files inside an existing folder report invalid input and retain a
  running widget. Incomplete new releases cannot activate.
- Failed validation/import/readiness stays failed; remove the folder, wait for
  cleanup, and republish. It does not retry endlessly, and since 2026-12-06 it is
  not retried after a runtime restart either: it shows as failed again until its
  folder is removed. A readiness failure says "Widget did not become ready within
  50 s of activation".
- A release whose widget id is already installed from another folder is rejected.
  Dev tools show a "Duplicate widget identity" interaction naming both folders,
  and the installed widget is unaffected. Delete the duplicate folder; nothing
  else changes.
- An installed unresponsive widget remains visible but disabled. Its open view
  shows **Unavailable**; readiness recovery enables it again.
- Unavailable commands are not queued. **Outcome unknown** means dispatch may
  have happened; inspect state before manually retrying.
- Widgets own storage. Consumers that need source data ingest their own version;
  this sample has no data volumes and does not delete external widget stores.

## Limits and checks

Installed-version updates, ~~crash/restart reconciliation,~~ production identity/TLS,
remote shells, widget sharing/events, Electron, logon startup and Aspire development
hosting are outside this slice. ~~After an interrupted runtime, inspect its owned
containers in Podman and remove/republish the release for recovery.~~

Stopping the runtime ends open live-change streams at once, so a connected shell no
longer delays shutdown. Before 2026-12-05 it held shutdown for the 30 s host
timeout. Widget containers keep running after the runtime stops, by design, and are
reused on the next start. Delete a release first if you want its container removed.

Restarting the runtime with the same `--Shell:CacheFolder` reconciles automatically.
If Podman is unreachable when the runtime starts, the runtime keeps running. The
developer tools log shows "Start-up reconciliation failed; retrying", and it retries
every 5 s (sooner after a folder change) until Podman answers.
It keeps each installation's id and origin, and reuses its running container. A
stopped container stays stopped and unavailable until you start it. A missing
container is recreated from the verified cache. A release folder deleted while the
runtime was stopped is uninstalled. Containers without this runtime's ownership
label are never touched, so no unrelated resources are pruned. This is verified by
acceptance scenarios with a simulated container runtime. ~~Restart against real Podman
is not yet covered by an automated test.~~ `RestartTests` also verifies, against real
Podman, that the running container is reused (same container id and start time), that
a removed container is recreated at the same origin, and that a release folder
deleted while stopped is uninstalled. Full Windows/browser support beyond this machine's
verified Chrome/Podman setup is not claimed.

```powershell
dotnet test tests/Calculator/Calculator.Tests --settings coverage.runsettings --collect:"XPlat Code Coverage"
dotnet publish tests/Fixtures/FaultWidget -c Release -o artifacts/fault-widget
dotnet test tests/Runtime/Runtime.Tests --settings coverage.runsettings --collect:"XPlat Code Coverage"
Push-Location src/Platform/Shell
npm test -- --grep-invert 'real HTTPS shell'
npx playwright test --config calculator.playwright.config.ts
$env:SHELL_INTEGRATED = '1'
npm test -- --grep 'real HTTPS shell'
Remove-Item Env:SHELL_INTEGRATED
Pop-Location
```

Run .NET checks sequentially: coverage instrumentation and concurrent builds of
the same test output can lock assemblies on Windows. Browser evidence uses dated,
unique directories; see the feature specification for retained commands/results.

[Feature agreement and verification](../features/first-shell-scenario.md)

[[Usage Index]] · [[Shell]] · [[Widget Distribution]] · [[Development Workflow]]
