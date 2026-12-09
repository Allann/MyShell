---
status: in-progress
status_date: 2026-12-06
---
# First Shell Hardening

Bring the initial implementation to [[Backend Engineering Standards]] so the
ecosystem supports many independent widgets and large user populations, advancing
[[Project Goal]]. The owner redirected routine engineering questions back to the
implementer; proceed from the agreed architecture and document those choices.

## Confirmed direction

- Stateless calculator evaluation; keypad/display state belongs to the page's view model.
- MVVM clarification, 2026-12-05: UI elements bind to a view model, which owns view logic and presentation state/actions. Services own domain knowledge/capabilities. Preserve domain functionality when changing UI; see [[Widget Presentations]]. This foundation precedes command declaration details.
- Presentation commands route from view to view model, which calls services as
  needed. The shell Clear contribution invokes the same view-model action through
  the narrow bridge. No separate view/backend target-format decision is needed.
- Bridge rules agreed 2026-12-05: shell commands and acknowledgements only,
  exact frame/origin checks, declared view commands only, disabled without an open
  view, and timeout as outcome unknown without retry. Canonical rules:
  [[Security and Isolation]].
- Closed lifecycle types, value objects, typed errors, deep modules and inward
  dependencies; shared versioned widget contracts.
- Persistent installation metadata and startup reconciliation, explicit allocation,
  event-driven internal notifications and a container-runtime seam.
- SQLite agreed 2026-12-05 for runtime installation/ownership/address metadata only;
  widget/user-data storage remains separate. See [[Widget Distribution]].
- Full gauntlet for runtime, light path for calculator, with the prompt's agreed
  mutation-test scope still to settle.

## Current-code review

- Confirmed: mutable singleton calculator state and keypad HTTP interface;
  duplicated manifests; string lifecycle states with dependent nulls; mixed runtime
  responsibilities; fixed container port/id-derived naming and spike connection
  default; in-memory installation registry; polling SSE/folder/health loops; inline
  runtime setup; string-state TypeScript contracts.
- Corrected finding: numeric overflow already produces a handled error, covered by
  `OversizedNumbersReportAnErrorInsteadOfBreakingTheBackend`; errors remain strings
  and the capability interface is still missing.
- Corrected finding: the folder-name phantom entry was reproduced and fixed before
  this prompt. `ReleaseValidationTests` uses an arbitrary folder name and asserts
  one manifest-identified entry. Retain and strengthen this regression during the
  refactor; do not reintroduce the bug just to create another red step.

## Baseline evidence, not hardening completion

2026-12-05: 18 calculator HTTP cases, 20 runtime cases, nine shell browser cases
(including real Chrome/Podman HTTPS flow), one calculator browser case, and the
TypeScript build pass. OpenCover/CRAP has zero methods above 30. The F5 preparation
and configured launch/authentication path pass a smoke check; actual VS Code F5
keypress was not automated.

Evidence: `TestResults/2026-12-05/first-shell-final-01`,
`first-shell-final-02`, and `first-shell-launch`. These tests include superseded
shared-state behavior; they do not prove revised AC-10. Reqnroll acceptance, DRY,
dependency-direction and mutation gates have not run for this refactor.

## Engineering decisions and execution

~~Port/origin allocation; startup reconciliation policy; evaluation capability
surface; mutation scope require further owner-choice questions.~~ Refined
2026-12-05: use professional engineering judgment within the agreed direction.
The [hardening design](../decisions/first-shell-hardening.md) records recovery,
allocation, capability, notification and verification choices. MVVM command routing
is settled; wire representation is an implementation concern. Raise only material
conflicts with user intent. Runtime acceptance/QA specification is being prepared
as the first full-gauntlet stage; implementation and gates remain incomplete.

## Progress

- 2026-12-05: revised AC-10 and step 1 (shared contract migration) are verified end
  to end: page-held calculator state, shell→frame bridge, versioned release format,
  and backend capability invocation through the runtime. Evidence and remaining
  steps: [feature verification](../features/first-shell-scenario.md#verification).
- 2026-12-05: refactor safety net in place. Local git baseline `b5ff883`, with all
  suites green from step 1 (evidence `TestResults/2026-12-05/hardening-step1-*`).
  Prior-art alignment now proceeds on branch `refactor/prior-art-alignment`.
- 2026-12-05: alignment step 1, [[Widget SDK]] extraction, is developed. The bridge
  protocol now has one definition, used by both the shell and the calculator, and
  every suite stays green (evidence `TestResults/2026-12-05/refactor-step1-sdk*`).
- 2026-12-05: alignment step 2, shell projection and enablement, is developed.
  `App.tsx` now only wires things together; projection and enablement are pure and
  unit-tested (see [[Shell Contributions]]).
- 2026-12-05: alignment step 3 is developed. There is a single contract source,
  and `hosting` is split from the manifest, still contract v1. See [[Widget Contract]].
- 2026-12-05: alignment step 4a is developed. The runtime stores a closed lifecycle
  (`src/Runtime/Runtime.Domain`) instead of string states, the snapshot joins the schema,
  and the shell uses the generated union. See [[Widget Availability]]. Next is 4b,
  the pure reconciliation `Plan`.
- 2026-12-05: alignment step 4b is developed. The pure `Reconciler.Plan` and its
  property tests are in place but not yet wired in; see [[Widget Execution]].
- 2026-12-05: alignment step 5a is developed: ports, adapters and fake-based
  orchestration tests. Next is 5b, the SQLite catalog, allocation and ownership,
  delivered through the agreed RH05–RH09 scenarios.
- 2026-12-05: alignment step 5b, together with step 6, is developed. It adds opaque
  installation ids and allocated origins, the SQLite catalog, ownership labels, and
  the `RuntimeAgent` executor with start-up reconciliation, replacing
  `ReleaseMonitor`. All 16 RH05–RH09 scenarios pass (see [[Widget Execution]]).
  Next is step 7: change feed, ingress slice and thin host.
- 2026-12-05: step 7, part 1 is developed. It adds the bounded registry change feed
  (SSE no longer polls), folder notifications with a 5 s safety rescan, and
  concurrency limits for installation and health work. RH10–RH12 pass, apart from
  the shell fallback scenario, which Playwright covers. A shutdown defect that
  predates this work was found and fixed: a connected shell held shutdown for 30 s.
  ~~Still to do in step 7: the ingress slice, the thin host and the required Podman
  connection.~~
- 2026-12-05: step 7 is complete.
  - `RuntimeOptions` is validated at start-up. The Podman connection, token and
    origin are required, and an error names the setting at fault; there is no
    `myshell-spike` fallback.
  - The ingress slice is `ShellIngress`: widget proxy, API guards, host check, CSP.
  - `Program` is three calls: `AddRuntime`, `UseShellIngress`, `MapRuntimeApi`.
  - F5 preparation passes the connection explicitly.
  - ~~Next is step 8: aln gates and fresh evidence.~~
- 2026-12-06: step 8 is complete; all alignment steps are developed.
  - The aln gates pass:
    - CRAP ≤ 30;
    - no duplication;
    - a reviewed dependency allow-list plus NetArchTest;
    - Stryker at 100% for `Plan`, the lifecycle, allocation and release validation;
    - fresh end-to-end evidence.
  - The full run exposed a regression from step 6: a brief Podman outage at start
    stopped the runtime. It is fixed: start-up is retried (see [[Widget Execution]]).
  - ~~Open: bindings for RH01–RH04 and RH13–RH18, which will also cover the
    executor's surviving mutants, and AC-20.~~ Done 2026-12-06; see below.
- 2026-12-06: the remaining runtime-hardening scenarios are bound, and AC-20 is
  developed.
  - Reqnroll: 60 scenarios pass. The 15 shell-behaviour scenarios (RH16, RH17
    docking and inspection, RH11 fallback) are tagged `@shell-suite`. They are
    reported as skipped with the shell tests that verify them, because the agreed
    boundary for shell behaviour is the shell suites. Three bridge unit tests were
    added for gaps those scenarios exposed.
  - Defects found and fixed test-first, details in [[Widget Execution]]:
    - duplicate widget ids replaced the installed widget (AC-20);
    - a failed release was retried after a restart;
    - the readiness deadline reported only "A task was canceled";
    - a late container start was reported as progress after withdrawal;
    - a caller cancelling after dispatch left no recorded outcome.
  - The QA procedure is now automated step by step; see its automation status.
  - Gates: CRAP 0 of 215 above 30, no duplication. Not run: the executor's mutation
    testing was stopped by Claude Code because memory was low; it is still to be
    re-measured.

- 2026-12-05: remaining steps resequenced around the runtime reconciler and [[Prior Art]] seams (widget SDK, single contract source, central enablement) in the [refactor prompt](../prompts/prior-art-alignment-refactor.md). ~~Proposed sequence; not started.~~ ~~Agreed and in progress (steps 1–7 developed).~~ All steps 1–8 developed 2026-12-06; ~~remaining scenario bindings are listed above~~ the remaining scenarios were bound the same day. Behaviour-preserving only.

[Hardening prompt](../prompts/first-shell-hardening.md) ·
[Feature agreement](../features/first-shell-scenario.md) ·
[[Shell Contributions]] · [[Widget Availability]] · [[Development Workflow]]
