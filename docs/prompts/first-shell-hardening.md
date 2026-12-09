# Prompt: harden the first shell scenario for the long term

Status: prompt for a future session, written 2026-12-05. It follows
[first-shell-scenario.md](first-shell-scenario.md). Its scope is redesign and
refactoring of existing `src/` code toward agreed standards; any new behaviour
still needs agreement first.

---

You are bringing the first shell scenario in `M:/myshell` (`src/Runtime/Runtime`,
`src/Calculator/Calculator.Ui`, `src/Platform/Shell` and their `tests/`) up to the owner's agreed
engineering standards. The aim is an implementation designed for many widgets and
very large user counts, not just this scenario. Follow `AGENTS.md` and
`.agents/skills/feature-delivery/SKILL.md`; they override anything below.

## 1. Read first

- `docs/vault/Backend Engineering Standards.md`: **the governing standard**.
- `docs/features/first-shell-scenario.md`: note the revised AC-10 and the AC-11 note.
- `docs/vault/Shell Contributions.md`, `Security and Isolation.md`,
  `Widget Availability.md`, `Widget Distribution.md`, `Events and Commands.md`,
  `Architecture Direction.md`.
- Skills to apply:
  - `making-illegal-states-unrepresentable`, `codebase-design`,
    `dotnet-skills:csharp-coding-standards`;
  - the `aln-*` pipeline. Use `aln-gauntlet`: the full path for the runtime, the
    lighter path for the calculator.

If the vault contradicts this prompt, the vault wins: ask one focused question.

## 2. Agreed decisions driving this work (2026-12-05)

- All standards in `Backend Engineering Standards` apply, in particular:
  - **APIs are stateless.** No in-memory per-user or per-instance server state.
    Design for potentially millions of users. Durable user state waits for a
    separate persistence decision.
  - Functional core, imperative shell. Closed state types and value objects.
    Result types, with ProblemDetails at the HTTP edge.
  - Deep modules and vertical slices. Thin `Program.cs`. Dependencies point inward.
  - Capabilities, not UI gestures. One shared, versioned widget-contract library.
  - Built for many widgets:
    - a persistent installed-widget store with startup reconciliation;
    - per-widget port and origin allocation;
    - event-driven change notification;
    - a container-runtime seam;
    - no spike defaults.
- **Revised AC-10:**
  - The calculator backend is a stateless `Evaluate(left, operator, right)` that
    returns a result or a typed error (division by zero, overflow, invalid operand).
  - Keypad/display state lives in the calculator page.
  - The contributed "Clear calculator" command reaches the open view through a
    narrow shell→frame message bridge.
- Commands may target a view (through the bridge) or a backend (through the
  existing authenticated runtime route in AC-11). The contract must say which.

## 3. Review findings to resolve

Verify each finding against the current code before acting; the code may have moved.

**Calculator**
1. `Calculation` is a lock-guarded mutable singleton: one display shared by every
   user. Replace it with a pure evaluation function and a stateless endpoint.
2. The API is a keypad (`POST /api/keys`), not a capability. Expose evaluation as a
   capability other widgets could call.
3. `decimal` overflow is not handled (it becomes a 500). Errors are strings.
4. The manifest is an anonymous object in `Program.Main`, duplicated in
   `release.json` and compared at install time. Generate both from the shared
   contract.

**Runtime**
5. `Widget.State` is a string with nullable fields that depend on it. Model the
   lifecycle as closed types: detected, validating, importing, starting, ready,
   unavailable, removing, removed, failed. Each state carries only the data valid
   for it. Transitions are a pure function.
6. God classes:
   - `Containers` mixes CLI execution, readiness, address tracking and command
     dispatch, and returns `IResult` from domain code;
   - `ReleaseMonitor` mixes scanning, validation, hashing, copying, orchestration
     and removal.

   Split these into deep modules behind seams, for example:
   - release source (folder);
   - release validation (pure);
   - artifact staging (I/O);
   - container runtime (Podman adapter);
   - readiness probe;
   - installed-widget store;
   - lifecycle orchestrator (pure decisions, effectful steps);
   - registry change notifications;
   - HTTP/SSE slices.
7. **Suspected bug:** `ReleaseMonitor.Validate` registers a widget under the
   folder name, then again under `release.Id`. If these differ, a phantom
   "starting" entry is left behind. Write a failing regression test first.
8. Single-scenario assumptions:
   - container naming is prefix + id;
   - every widget listens on fixed port 8080;
   - the origin is derived from the id;
   - `myshell-spike` is a default;
   - there is no update/replace path.

   Replace these with allocation and configuration that scale to many widgets.
   Updates remain out of scope, but the design must not block them.
9. Nothing survives restart: the registry is in memory and there is no
   reconciliation, so a runtime restart orphans containers. Add a persistent
   installed-widget store (choose and agree the mechanism) and startup
   reconciliation against Podman.
10. Polling everywhere: a 250 ms loop per SSE client, a 5 s folder scan, 5 s
    health checks. Use change notifications inside the runtime (for example a
    channel or observable registry), so SSE pushes on change. Use a folder watcher
    plus a periodic rescan as a safety net. Health probing must scale with widget
    count.
11. Authorization, CSP, routing and configuration are inline in `Program.Main`.
    Move them into named, tested middleware and options (validated at startup).

**Shell**
12. The registry snapshot is untyped JSON with string states. Mirror the contract's
    closed lifecycle types in TypeScript, as a discriminated union.

## 4. Open questions. Grill the owner one at a time before changing behaviour

Give a recommendation and tradeoff for each, then record answers in the vault and spec.

1. **Bridge rules.** Proposed:
   - the shell posts only to the specific frame's exact origin;
   - the page accepts messages only from the shell origin;
   - messages are typed `{ type: "command", commandId, requestId }`;
   - the page replies with an acknowledgement;
   - commands are not declared by the view → rejected;
   - no open view → the command is disabled in the shell;
   - no acknowledgement within a deadline → "outcome unknown", never retried.

   Is a page→shell direction needed now? Proposed: acknowledgements only.
2. **Command declaration.** Proposed:
   `commands: [{ id, title, target: { kind: "view", viewId } | { kind: "backend", path } }]`,
   versioned via a `contractVersion` field in the manifest.
3. **Installed-widget store mechanism.** Proposed: SQLite owned by the runtime,
   holding installation records only, not user data. Confirm this does not
   pre-empt the separate persistence decision.
4. **Port and origin allocation.** Proposed: Podman-assigned host ports recorded
   in the store; origins `{widgetId}.dev.localhost` validated as unique; reject
   duplicate ids across folders.
5. **Reconciliation policy at startup.** Proposed:
   - containers carrying the runtime's ownership label but missing from the
     store → removed;
   - store entries whose container is missing → reinstalled from the cached
     release, or marked failed.
6. **Calculator capability surface.** Proposed: `POST /api/evaluate` with typed
   operands, plus a capability declaration in the manifest. Widget-to-widget
   calling stays out of scope.
7. **Scope of mutation testing.** Proposed: the lifecycle transition function,
   release validation, calculator evaluation.

Summarise, get explicit confirmation, and update `docs/features/first-shell-scenario.md`.
Change AC-10 and AC-11, and add new criteria for restart reconciliation and
many-widget allocation, each with stable identifiers.

## 5. How to refactor

- Before touching a module, make sure its current behaviour is pinned by
  passing tests at the public boundaries:
  - calculator HTTP;
  - runtime HTTP/SSE with a real release folder and Podman;
  - shell Playwright.

  Add characterization tests where coverage is missing.
- Refactor in small steps, keeping the tests green. For new or changed behaviour
  (stateless evaluation, bridge, reconciliation, allocation): write a failing
  test, see it fail for the right reason, then do the minimum to pass.
- Use the seams so most orchestration tests run without Podman, using fakes at
  the container-runtime interface. Keep a small set of real-Podman integration
  tests and the real Chrome end-to-end scenario.
- Use Gherkin/Reqnroll for acceptance criteria where `aln-specifier` applies.
  Run `aln-crap` (≤ 30), the duplication check, `aln-architect` dependency
  direction, and `aln-hardener` on the agreed critical modules.
- Store evidence in dated `TestResults/` folders that later runs cannot
  overwrite. Never report unrun checks as passed.
- Clean up only test-owned resources. Never change certificate trust.

## 6. Documentation

- Update the spec's verification table with criterion → test mapping, commands,
  results and dates.
- Update `docs/vault/Shell Usage.md` (or the current guide) with any changed
  commands or behaviour.
- Update vault notes with dated statuses (`Shell Contributions`,
  `Security and Isolation`, `Widget Availability`, `Widget Distribution`).
  Strike through superseded lines.

## 7. Done means

- All agreed criteria, including the revised AC-10 and the new reconciliation
  and allocation criteria, pass in a fresh run on the current code.
- The aln gates pass.
- No server-side user or instance state remains.
- Spec, vault and behaviour agree.

Report what changed, the actual results, and the remaining limits.
