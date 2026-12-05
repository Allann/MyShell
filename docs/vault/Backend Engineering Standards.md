---
status: agreed
status_date: 2026-12-05
---
# Backend Engineering Standards

Agreed by the owner on 2026-12-05 for all C# backends: runtime and widgets.
They exist because the first shell scenario was built for one scenario, not for
many widgets over the long term.

## Design

- Functional core, imperative shell: pure domain functions over immutable records.
  Podman, files, HTTP and clocks are only at the edges, behind narrow interfaces.
- Illegal states unrepresentable: model state as closed types, not strings plus
  nullable fields. Use value objects for ids, versions, hashes, origins and ports.
- Explicit results: return a result/error type for expected failures; use exceptions
  only for the exceptional. At the HTTP edge, map errors to ProblemDetails.
- Deep modules and vertical slices: a feature owns its endpoint, handler and domain.
  Keep `Program.cs` thin with `Add*`/`Map*` extensions. Dependencies point inward.

## Widgets

- Backends expose capabilities, not UI gestures. ~~Operations are stateless, or
  their state is explicitly scoped (session, instance or owner).~~
- Refined 2026-12-05: APIs remain **stateless**. No in-memory per-user or
  per-instance state on servers: the design must anticipate very large user
  counts (potentially millions). Durable user state waits for a separate
  persistence decision (open). Transient interaction state lives in the widget's page.
- Clarified 2026-12-05: presentations follow MVVM as described in [[Widget Presentations]]. The view model owns view logic and transient presentation state; domain knowledge belongs in services. A change of UI must not require changing domain behavior. This does not relax the stateless backend requirement.
- The widget contract (manifest and release descriptor) is defined once in a
  shared, versioned library, so served and released declarations cannot drift.

## Built for many widgets

- Persistent installed-widget store, reconciled with the container runtime at
  startup. No orphaned containers.
- Per-widget port and origin allocation; no fixed ports or naming tied to a single widget.
- Event-driven change notification internally; polling only as a fallback.
- The container runtime sits behind a seam, so orchestration logic can be tested
  without Podman; real-Podman tests stay at integration boundaries.
- No spike-specific defaults (such as the `myshell-spike` connection) in production code.

## Quality gates

- The `aln-*` pipeline:
  - Gherkin/Reqnroll acceptance specs;
  - CRAP ≤ 30 and a duplication check;
  - dependency-direction checks;
  - mutation testing for critical modules.
- Nullable enabled and warnings as errors; analyzers on.
- Test-first per [[Development Workflow]].

[[Development Workflow]] · [[Technology Direction]] · [[Architecture Direction]] · [[Widgets]]
