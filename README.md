# MyShell

An ecosystem where people start, use and stop any number of **widgets** that share
resources, knowledge and actions. Each widget is an independent unit with its own
backend and UI. A **shell** hosts the widgets, and losing one widget disables only
the features that depend on it.

> **Status:** early development. The first browser shell scenario works end to end
> on Windows with Chrome and Podman: empty shell → install → use → uninstall. A
> Calendar widget and a standalone Organisation widget are in progress. Production identity/TLS, remote shells, widget
> events and the Electron wrapper are planned but not built yet.

## How it works

```
 Chrome ──HTTPS──▶ Runtime (ASP.NET Core) ──Podman──▶ widget containers
   │                 │  serves the shell UI             (Calculator, Calendars, …)
   │                 │  watches an approved-releases folder
   │                 └─ HTTP/JSON + server-sent events to the shell
   └─ Shell (React) hosts each widget view in an isolated frame on its own origin
```

- **Runtime** (`src/Runtime/Runtime*`): a per-user local agent. It watches an
  admin-approved folder for widget releases, verifies and imports their images, runs
  them in Podman, and reconciles state after a restart.
- **Shell** (`src/Platform/Shell`): a TypeScript, React and Vite UI. It shows installed
  widgets, their commands, availability and developer tools.
- **Widget contract** (`src/Platform/Widget.Contracts`): the versioned release and manifest
  format, with a JSON schema.
- **Widget SDK** (`src/Platform/WidgetSdk`): the `postMessage` bridge between the shell and
  widget frames. Each widget bundles it.
- **Sample widgets**: `src/Calculator/Calculator.Ui*` (stateless calculator),
  `src/Calendar/Calendars*` (jurisdictions, public-holiday rules and working-day calendars)
  and `src/Organisation/Organisation*` (units, positions, locations, placements and reporting
  lines, effective-dated).
- **Spikes** (`spikes/`): feasibility experiments kept as evidence. They are not
  production code.

## Prerequisites

- Windows
- .NET SDK **10.0.404** (pinned in [global.json](global.json))
- Node.js and npm
- Chrome
- Podman with a running `myshell-spike` connection
- A trusted ASP.NET development certificate that covers `*.dev.localhost`

The tests never change certificate trust.

## Quick start

There are three scenarios. Each one has its own folder under `artifacts/`:

| Scenario | Preparation script | Scenario folder |
| --- | --- | --- |
| First shell (Calculator) | `scripts/Prepare-FirstShellScenario.ps1` | `artifacts/first-shell` |
| Calendar and calculator | `scripts/Prepare-CalendarScenario.ps1` | `artifacts/calendar-scenario` |
| Organisation | `scripts/Prepare-OrganisationScenario.ps1` | `artifacts/organisation-scenario` |

Each preparation script builds the runtime and shell, packages the widget images
into `releases/` and writes the runtime settings, with a fresh session token, to
`debug.env`. Both ways of starting below use the same script.

### From VS Code

1. Open the folder and install the recommended **C#** extension.
2. In **Run and Debug**, choose **Calendar and calculator scenario** or
   **Organisation scenario**, then press **F5**.
3. The pre-launch task runs the preparation script, and the shell opens in your
   default browser.

### From the command line

From the repository root in Windows PowerShell:

```powershell
# 1. Prepare: build, package the widgets and write debug.env
powershell.exe -NoProfile -ExecutionPolicy Bypass -File scripts/Prepare-FirstShellScenario.ps1
$scenario = 'artifacts/first-shell'

# 2. Load the generated settings into this session
Get-Content "$scenario/debug.env" | ForEach-Object {
  $name, $value = $_ -split '=', 2
  Set-Item -Path "Env:$name" -Value $value
}

# 3. Start the runtime; it prints "MyShell launch URL: https://..."
dotnet src/Runtime/Runtime/bin/Debug/net10.0/Runtime.dll
```

Open the printed URL in Chrome. The URL contains the session token, so don't share
it. Press **Ctrl+C** to stop the runtime.

For the Calendar scenario, run `Prepare-CalendarScenario.ps1` instead and set
`$scenario = 'artifacts/calendar-scenario'`. For Organisation, run
`Prepare-OrganisationScenario.ps1` and set `$scenario = 'artifacts/organisation-scenario'`.

### Install and uninstall widgets

The shell starts empty. While the runtime is running, install a widget by copying
its prepared release into the approved folder. In a second terminal, set
`$scenario` again first:

```powershell
Copy-Item -LiteralPath "$scenario/releases/calculator" `
  -Destination "$scenario/approved" -Recurse
```

The Calendar scenario also has `releases/calendars`. The Organisation scenario also has
`releases/organisation`. To uninstall a widget, delete
its folder from `approved`. Wait for cleanup to finish, as shown in developer tools,
before you stop the runtime.

The approved folder keeps its contents between runs, so later starts may not be
empty. Widget containers keep running after the runtime stops, by design, and are
reused on the next start.

For publishing your own release, running the runtime with explicit `--Shell:*`
arguments and troubleshooting, see [Shell Usage](docs/vault/Shell%20Usage.md) and
[Calendar Usage](docs/vault/Calendar%20Usage.md) and
[Organisation Usage](docs/vault/Organisation%20Usage.md).

## Build and test

```powershell
dotnet build MyShell.slnx
dotnet test tests/Calculator/Calculator.Tests
dotnet test tests/Runtime/Runtime.Tests        # needs Podman
Push-Location src/Platform/Shell
npm ci
npm run test:unit
npm test -- --grep-invert 'real HTTPS shell'
Pop-Location
```

Run the .NET test projects one at a time. On Windows, concurrent builds and coverage
instrumentation can lock assemblies. Some suites depend on local setup: the
real-Podman tests and the integrated Chrome tests (`SHELL_INTEGRATED=1`). The
usage guides list the full set of checks.

The solution also has acceptance tests written in Gherkin (Reqnroll), architecture
tests that enforce module dependency direction
([tools/architecture](tools/architecture/dependency-rules.json)) and Playwright
browser suites.

## Repository layout

| Path | Contents |
| --- | --- |
| `src/` | One folder per feature (`Calculator`, `Calendar`, `Organisation`, `Runtime`) holding its projects, plus `Platform` for the shell, widget contract, widget SDK and shared event library |
| `tests/` | Unit, acceptance, architecture, integration and browser tests, in the same feature folders as `src/`; `tests/Fixtures` holds shared test widgets |
| `spikes/` | Feasibility experiments and their tests |
| `scripts/` | Scenario preparation and QA scripts (PowerShell) |
| `docs/vault/` | Obsidian vault: the source of truth for goals, decisions, status and usage |
| `docs/features/` | Agreed feature specifications and acceptance criteria |
| `docs/decisions/` | Architecture decision records |
| `docs/reviews/` | Review records from the delivery pipeline |

## Documentation

The [vault](docs/vault/Ecosystem%20Map.md) holds the current intent and decisions.
Start with these notes:

- [Project Goal](docs/vault/Project%20Goal.md)
- [Ecosystem Map](docs/vault/Ecosystem%20Map.md): every concept note, linked
- [Usage Index](docs/vault/Usage%20Index.md): practical guides
- [CONTEXT.md](CONTEXT.md): glossary

Every vault note has a status (discussed, agreed, developed and so on) defined in
the [Status Guide](docs/vault/Status%20Guide.md). Only notes marked developed or
verified describe working behaviour.

## Contributing

Read [AGENTS.md](AGENTS.md) first. In short:

1. Agree the feature and its acceptance criteria. Record them in `docs/features/`.
2. Work test-first: write a failing test, then the minimum code to pass it.
3. Update the vault and the usage guides in the same change.

See [Development Workflow](docs/vault/Development%20Workflow.md) and
[Backend Engineering Standards](docs/vault/Backend%20Engineering%20Standards.md).
