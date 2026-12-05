---
status: agreed
status_date: 2026-12-05
---
# Development Workflow

- Keep every change aligned with [[Project Goal]].
- Clarify foundation concepts before detailed usage policies.
- Grill one question at a time until shared understanding is confirmed.
- Document agreed features under `docs/features`.
- Agree acceptance criteria and public test boundaries.
- Write and run a failing test before implementing each behavior.
- Follow [[Backend Engineering Standards]] for all C# backends.
- Agreed 2026-12-05: the workspace is a local git repository (no remote). Commit a baseline, then after each green refactor step; build output, `artifacts/` and `TestResults/` are not versioned.
- Maintain usage guides here as features develop.
- Keep vault notes brief, linked, and dated with their current status.
- Update the vault whenever decisions, corrections, conflicts, or status changes arise.
- Reconcile conflicting documents; keep this vault the central source of truth.

## First shell scenario verification

Agreed 2026-12-05; test boundaries, not executed results:

- Calculator backend over HTTP, headless.
- Runtime public HTTP/SSE API with a real release folder and real Podman.
- Shell Playwright checks against a stub runtime, covering states, developer tools, docking/pop-out and overlay.
- One real Chrome flow: empty shell, install, calculate, remove; ordinary TLS validation.
- Follow the feature-delivery red/green sequence after full feature confirmation. These boundaries do not authorize implementation before that confirmation.

## Deferred Aspire development mode

~~Requested 2026-12-05; optional extension under discovery, not agreed scope.~~ Agreed 2026-12-05: postpone Aspire orchestration and direct-process development until after the initial container-based shell scenario.

- Run the runtime, shell and calculator through Aspire, with OpenTelemetry visibility. Runtime instrumentation itself is ~~being discussed~~ agreed separately in [[Runtime Telemetry]] (2026-12-05; implementation deferred). It does not require Aspire orchestration.
- During debugging, build/run the calculator backend directly, skipping image creation and deployment; expose it to the shell once ready.
- Owner suggested discovering calculator source from its source folder and treating an API stop in Aspire as a widget stop.
- Supports [[Project Goal]] by shortening the development loop and exposing lifecycle behavior. Discovery/registration, explicit mode selection versus debugger detection, startup ordering and stop/restart semantics remain open for later discovery.
- Owner reports a comparable workflow in the other Blazor shell project, with more complicated compiled-DLL lifecycle handling. This is reference experience, not verification of this project.
- Aspire is development orchestration; the approved-folder/container scenario still needs its own verification.

[[Ecosystem Map]] · [[Vault Maintenance]] · [[Status Guide]] · [[Usage Index]]
