# First shell scenario

Status: In progress — 2026-12-05.
AC-10 under revision; whole implementation to be brought to [Backend Engineering Standards](../vault/Backend%20Engineering%20Standards.md).
Backend and release-validation increments verified; full scenario pending.

## Problem and outcome

Prove that people can start, use and stop independently installed widgets without breaking the shell, and developers can observe the ecosystem.
This advances the [Project Goal](../vault/Project%20Goal.md).
The first real widget is a calculator.

## Agreed scope

Owner confirmation of the consolidated agreement on 2026-12-05: “yes, make sure you document it”.
The preceding agreement covered the shell, installation, lifecycle, failures, calculator, dev tools, stack, test boundaries and exclusions below.
Earlier individual decisions are recorded in the vault.

New src/ and tests/ projects: C#/.NET 10 runtime with YARP, React/TypeScript/Vite shell and C# calculator serving its web assets in Podman.
Use the pinned SDK and existing myshell-spike connection.
Production code must not reference spike projects.
Reimplement useful ideas test-first.

Widgets own their data; dependent widgets ingest and retain their own version because the source widget is not guaranteed to run.
~~The calculator has temporary backend memory only.~~ Superseded by stateless backend evaluation and MVVM: presentation state/view logic belongs to the view model; domain knowledge and capabilities belong to services.
This preserves domain functionality when the UI changes.
See [Widget Presentations](../vault/Widget%20Presentations.md).
No shell-managed data preservation or generic external-data deletion is introduced here.

Excluded: Electron, installed-version updates/replacement, remote shells or multiple runtimes, widget-to-widget sharing, events/broker, production identity and certificate provisioning, startup at logon, Aspire orchestration and direct process development hosting.
Aspire is deferred, not rejected.

## Acceptance criteria

- AC-1: The browser shell starts with zero widgets and remains usable.
- AC-2: A widget serves a fixed-path manifest on its separate origin containing id/title/version, views (sidebar entries and embedded pages), and commands (id/title).
  Only ready widgets have usable contributions.
- AC-3: The admin-approved install folder establishes trust without an id allow-list.
  Publish release.json last beside image.tar; validate SHA-256 before and after local copying.
  Incomplete/invalid releases cannot activate.
- AC-4: Poll releases every five seconds.
  Valid calculator installation starts automatically, appears as Starting on detection, and becomes Ready only after a real response, within 60 seconds of complete publication with Podman running.
- AC-5: Deleting an entire release folder uninstalls: stop/remove its owned container and runtime-owned image tag, remove shell entries, and return an active removed view to home.
  Missing files in an existing folder report invalid release without uninstalling an already-running widget.
  No removal placeholder.
- AC-6: Push registry changes over authenticated SSE; use five-second polling fallback when disconnected.
  Removal reaches the shell within seven seconds with SSE, twelve seconds on fallback.
  Container cleanup may continue afterward; show cleanup progress in dev tools.
- AC-7: An installed unresponsive widget stays visible with disabled entries and an Unavailable open view.
  Readiness recovery restores usability without reinstall; the rest of the shell remains usable.
- AC-8: Failed validation/import/readiness remains diagnosable as failed with no usable contributions.
  Recovery requires folder removal and republication rather than endless automatic retries.
- AC-9: Calculator keypad supports one binary operation at a time: addition, subtraction, multiplication, division, decimals and Clear.
  No expression parser, precedence or parentheses.
  For example 2 + 3 = 5; division by zero shows an error.
  Evaluation happens over HTTP in the widget backend, testable headless.
- ~~AC-10: Temporary calculation state belongs to backend memory; keypad Clear and contributed Clear calculator reset the same state and display.
  Restart loses state; no disk persistence.~~ Superseded 2026-12-05: the owner said it "needs revision" to meet [Backend Engineering Standards](../vault/Backend%20Engineering%20Standards.md) (no process-wide shared state; a capability API, not keypad gestures).
  Replacement pending agreement.
- AC-10 (revised 2026-12-05, owner chose UI-held state): the calculator backend is a stateless capability `Evaluate(left, operator, right)` returning a result or a typed error (such as division by zero or overflow), with no server-side calculation state.
  Keypad/display state and view logic live in the calculator page's view model; UI elements bind to it.
  Domain evaluation belongs to a service, independent of UI structure (MVVM clarification, 2026-12-05).
  The contributed "Clear calculator" command reaches the open calculator view through a narrow shell→frame message bridge.
  Bridge rules agreed 2026-12-05: only shell commands and acknowledgements; exact frame/origin checks; undeclared commands rejected; commands disabled without an open matching view; acknowledgement timeout means outcome unknown with no automatic retry.
  Page-initiated requests are deferred.
  See [Security and Isolation](../vault/Security%20and%20Isolation.md).
  ~~Command declaration format remains under discovery.~~ The bridge is transport to the presentation, not a design that places view logic in DOM handlers.
  Refined 2026-12-05: commands route from view to view model; the view model calls services when domain work is needed.
  A view/backend target discriminator is not an agreed requirement.
  The wire representation is an implementation design detail of the shared versioned contract, not a remaining owner-choice question.
- ~~AC-11: Commands route shell → authenticated runtime → widget endpoint.~~ Refined 2026-12-05: presentation commands invoke view-model actions; the shell's Clear contribution reaches the same action through the agreed frame bridge.
  View models invoke backend domain capabilities as needed; authenticated runtime routing remains available for backend capability calls where applicable.
  Unavailable targets reject before dispatch and never queue.
  A post-dispatch timeout has outcome unknown, distinct from unavailable, and never auto-retries.
- AC-12: Dev tools show id/title/version/origin, lifecycle state, container/image names, release path, raw manifest and contributions.
  Timestamped interactions cover detection, hashing, import, start, ready, commands/results, removal, cleanup and errors.
- AC-13: Dev tools are available in every build via a toggle, retaining open/closed preference for the browser session.
  Pop out replaces the sidebar with one live separate window; Dock returns it.
  Closing hides tools; reopening docks them.
  Refresh restores previously open tools docked without opening another window.
- AC-14: While tools are open, docked or detached, focusable ? markers identify sidebar entries, commands and frame boundaries.
  Hover/focus shows widget id, contribution id/kind, origin/version/state.
  The surrounding overlay permits clicks through; widget internals are out of scope across origins.
- AC-15: Reuse the existing trusted ASP.NET development certificate for *.dev.localhost without changing trust.
  Protect narrow runtime APIs with a session bearer token and host/origin checks; frames cannot acquire host authority.
  No browser container socket or arbitrary host command API.
- AC-16: Propagate request cancellation; verify delayed absence of effects, timeout ambiguity and failure-injected cleanup.
  Clean up only test-owned resources.
  Retain dated evidence that later runs cannot overwrite.
- AC-17: All agreed checks pass freshly: calculator HTTP, runtime HTTP/SSE with real release files and Podman, shell Playwright with stub runtime, real Chrome empty → install → calculate → remove with ordinary TLS, TypeScript build, OpenCover and C# CRAP threshold 30.
  Documentation reflects verified behavior.
- AC-18: Requested 2026-12-05 after the agreement: “before we finish, can you add a launch setting file so that I can easily select the scenario in VS Code and hit play (F5).” Provide a First shell scenario launch configuration that builds the runtime/shell and prepares a calculator container release outside the install folder, then opens the empty shell with a generated local session credential.
  Keep the real container workflow; Aspire/direct-process hosting remains deferred.
  Document the prerequisites and install step.

## Test boundaries

### Hardening execution direction — 2026-12-05

The owner redirected discovery away from routine engineering questions and asked us to apply their agreed architectural direction.
MVVM command handling, stateless domain capabilities, SQLite operational metadata and the governing standards remain the intent.
Routine recovery, allocation, protocol and test-scope decisions are documented in the [hardening design](../decisions/first-shell-hardening.md), rather than repeatedly requesting owner choices.
This is engineering judgment, not a claim that the owner individually confirmed every implementation choice.

- AC-19: Runtime installation metadata survives restart in SQLite.
  Reconciliation reuses/probes known owned containers, repairs missing approved installations from validated cache, removes releases withdrawn while offline and cleans up only this runtime's orphaned resources.
  Missing/invalid recovery artifacts fail visibly.
- AC-20: Independently allocate installation/container identity and unique origins; use the release-declared internal port and Podman-assigned loopback host port.
  Persist allocations.
  Duplicate widget ids cannot replace or disable an existing installation.
  Different folder names and ports do not create phantom widgets.
- AC-21: Filesystem notifications plus safety rescan and bounded health work feed event-driven bounded registry/SSE subscriptions.
  Client disconnect releases its subscription; slow clients cannot cause unbounded queues or block other widgets.
- AC-22: Strong domain models, typed results, shared versioned contracts, thin host composition and inward dependencies satisfy the governing backend standards.
  Runtime full-gauntlet and calculator light-path checks (including focused evaluation mutation testing) pass with retained, source-associated evidence.

Hardening persistence decision, 2026-12-05: SQLite stores runtime installation, container ownership and address metadata.
Widget/user-data persistence remains undecided.
~~Startup reconciliation policy is still under discovery; new stable criteria will be added after the consolidated hardening agreement.~~ The policy is recorded in the [hardening design](../decisions/first-shell-hardening.md) and specified by `Reconciliation.feature` (RH05–RH09); developed 2026-12-05.

Calculator public HTTP interface headless; runtime public HTTP/SSE with real release folder/Podman; shell browser UI with stub runtime including pop-out and overlay; one real Chrome integrated scenario with ordinary certificate validation.
Write/run a meaningful failing behavior test before its implementation, then pass it and update usage.
Compilation/setup failures are not red steps.

## Verification

### Hardening increments — 2026-12-05

- Revised AC-10, calculator side: `dotnet test tests/Calculator/Calculator.Tests` passes 12 (stateless evaluate, typed ProblemDetails, versioned manifest, removed stateful endpoints).
  `npm run test:unit` in `src/Platform/Shell` passes 17.
  These cover the shell `PresentationBridge`, the calculator view model and the presentation command receiver; each was red for missing behaviour first.
  The calculator browser suite passes 4 (page-held state, independent views, bridge Clear acknowledged, undeclared command rejected).
  Disconnecting the page receiver made both bridge cases fail.
- Step 1, contract migration (2026-12-05):
  - `Widget.Contracts` holds pure release/manifest validation that returns typed problems; `tests/Platform/Widget.Contracts.Tests` passes 23, red first.
  - The runtime reads `WidgetRelease`, uses the declared container port and health/manifest paths, compares the served manifest canonically, passes the shell origin to containers, and invokes declared backend capabilities at `/api/widgets/{id}/capabilities/{capability}`.
  - Runtime tests were rewritten to the new format; 8 failed against the old runtime.
    Afterwards: 16 fast and 4 real-Podman runtime tests pass (evidence `TestResults/2026-12-05/hardening-step1-runtime/podman-2.trx`).
  - The shell uses typed contract mirrors and routes view commands through the bridge. 10 shell browser tests pass; the 3 command tests failed when dispatch was disabled.
  - Real Chrome/HTTPS/Podman install → calculate → bridge Clear → uninstall passes (`hardening-step1-integrated`).
  - Fixture regression found and fixed: the added `dotnet publish` held redirected output via reused MSBuild nodes (15 min).
    Build servers and node reuse are now disabled; the Podman scenarios take 1m29s again.
- Prior-art alignment step 1, widget SDK extraction (2026-12-05, behaviour-preserving):
  - `src/Platform/WidgetSdk` owns the bridge protocol and the presentation receiver.
    The shell imports it as a package, and the calculator bundles it into `wwwroot/sdk/` at build.
    The duplicated `presentation-commands.js` is deleted, and the receiver tests moved unchanged to `tests/Platform/WidgetSdk.Unit`.
  - Mutation check: a receiver that always rejects fails the SDK unit test and the real-browser Clear test.
  - Results after the change:
    - unit 17;
    - calculator browser 4;
    - shell browser 10 (1 skipped);
    - runtime 20, including 4 real-Podman;
    - calculator HTTP 12;
    - contracts 23;
    - integrated Chrome/HTTPS/Podman 1.
- Prior-art alignment step 2, shell projection and enablement (2026-12-05, behaviour-preserving):
  - Pure functions in `workspace.ts`: `visibleWidgets`, `navigation`, `enablement` and `openView`, plus 8 unit tests that failed first against a stub.
  - `App.tsx` only wires things together.
    `Navigation` and `ViewHost` (frame and bridge commands) are separate components.
  - Results: unit 25, shell browser 10 (1 skipped), integrated Chrome/HTTPS/Podman 1.
- Prior-art alignment step 3, contract source of truth and manifest/release split (2026-12-05; owner decisions Q3 = JSON Schema source, Q1 = split but stay v1):
  - `hosting` moved from the manifest to the release; widgets export `--export-declaration` (manifest + hosting). 2 split tests failed first.
  - Contract JSON numbers are strict: a port written as a string is rejected.
    Its test failed first; this was found by the drift test.
  - `widget-contract.schema.json` is the source.
    `SchemaDriftTests` compares names, JSON kinds, required fields and validation rules; 4 deliberate schema mutations each failed it.
    TypeScript types are generated into the widget SDK; a stale file fails a unit test and the SDK build.
  - Results:
    - contracts 41;
    - unit 26;
    - shell browser 10 (1 skipped);
    - calculator browser 4;
    - runtime 20, including real Podman;
    - calculator HTTP 12;
    - integrated Chrome/HTTPS/Podman 1.
  - The prepare script's `release.json` validates against the schema with an independent validator (Python `jsonschema`).
- Prior-art alignment step 4a, closed runtime lifecycle (2026-12-05; owner decision Q2 = exactly today's seven states):
  - `src/Runtime/Runtime.Domain` holds `WidgetLifecycle`, where each state carries only its valid data, plus pure transitions and the projection to the wire status. 18 of its 19 first tests failed against a stub; the 19th was satisfied by the stub.
  - The registry stores it.
    The JSON is unchanged.
  - The snapshot schema is a union keyed by `state`.
    Drift and conformance tests caught each deliberate snapshot-schema mutation once the conformance test also covered unread releases.
  - Results:
    - domain 20;
    - contracts 46;
    - unit 26;
    - shell browser 10 (1 skipped);
    - calculator browser 4;
    - runtime 20, including real Podman;
    - calculator HTTP 12;
    - integrated Chrome/HTTPS/Podman 1.
- Prior-art alignment step 4b, pure reconciliation plan (2026-12-05):
  - `Reconciler.Plan(scan, tracking, widgets) → actions + next tracking` reproduces `ReleaseMonitor`'s folder rules.
  - Tests: 9 examples, 8 CsCheck properties and the existing lifecycle tests, 37 in all. 10 failed against an empty plan; the rest are "nothing happens" rules.
  - 6 hand-made mutants were killed.
  - The settle property exposed a preserved quirk: a missing archive is also reported as partial on the next scan (see the vault's Widget Execution note).
  - Not yet wired in; no runtime behaviour changed.
- Prior-art alignment step 5a, ports and adapters (2026-12-05, behaviour-preserving; owner decision Q5: no `kube play` spike, direct Podman adapter):
  - `Runtime.Domain` ports, `Runtime.Infrastructure` adapters.
    `Containers` and `ReleaseMonitor` hold no Podman CLI, probe HTTP or file-system code.
  - 5 fake-based orchestration tests run in about 50 ms; 3 mutants of the orchestration were each killed.
  - Results: runtime suite 25, including real Podman; calculator HTTP 12; contracts 46; domain 37; integrated Chrome/HTTPS/Podman 1.
- Prior-art alignment steps 5b and 6: catalog, allocation, ownership and executor (2026-12-05).
  - Opaque `InstallationId`s with allocated origins, container names and image tags.
  - `SqliteInstallationCatalog`, tested by reopening the database file.
  - Podman ownership labels with inspect and labelled listing, tested against real containers, including an unlabelled look-alike.
  - The `RuntimeAgent` executor wires in `Plan`, replaces `ReleaseMonitor` and reconciles at start-up.
  - The Reqnroll RH05–RH09 bindings (`Reconciliation.feature`, 16 scenarios) were all red against an empty agent, then green.
  - 1 ordering defect was found and fixed: a withdrawal finished before its widget was marked removing.
  - Mutants killed: 3 in the agent and 1 orchestration case (no removal of an unowned container).
  - Results (`TestResults/2026-12-05/refactor-step5b`):
    - domain 47;
    - infrastructure 6;
    - contracts 46;
    - calculator HTTP 12;
    - acceptance (reconciliation) 16;
    - runtime 27, including real Podman;
    - unit 26;
    - shell browser 10;
    - calculator browser 4;
    - integrated Chrome/HTTPS/Podman 1, now on an opaque origin.
  - Not covered: ~~restart against real Podman~~ (covered since by `RestartTests`: reuse, recreate from cache and offline uninstall on real Podman; 2 agent mutants killed); duplicate widget ids across folders (AC-20).
    The other acceptance features are still unbound.
- Shutdown defect, found during F5 use (2026-12-05).
  A connected shell's `/api/changes` stream ended only on client disconnect, so stopping the runtime waited the 30 s host shutdown timeout.
  This predates the change feed.
  `ShutdownTests` with real Kestrel was red at 30.0 s.
  The stream now also ends on `ApplicationStopping`, and shutdown takes 0.2 s.
- Prior-art alignment step 7, part 1: change feed, notifications and limits (2026-12-05; owner chose to deliver RH10–RH12 in this step).
  - `Registry.Subscribe`: each observer gets a bounded latest-revision channel (capacity 1, DropOldest), with the current revision delivered first.
    Disposing it releases the subscription.
    Storing an identical widget is no change.
    SSE waits on its subscription instead of polling every 250 ms.
  - `RuntimeLoop`: ticks on settled folder notifications or the 5 s safety rescan.
  - `RuntimeLimits`: at most 4 installations and 4 health probes in flight.
    Health refresh uses `TryReplace`, so it cannot overwrite a concurrent removal.
  - Bindings were red, then green:
    - RH10: a lost notification is found by the 5 s rescan on a fake clock.
    - RH11: slow subscriber, unchanged registry, disconnect.
    - RH12: activation limit, health limit, slow activation.
      Slow activation passed before any change; the agent never awaited install jobs.
  - The RH11 disconnected-shell fallback scenario is shell behaviour.
    It is covered by Playwright `lifecycle.spec.ts` and stays unbound in Reqnroll.
  - A hang during RH12 development was a harness defect: a step awaited a tick that was waiting on held probes.
    It is fixed in `RuntimeWorld.BeginTick`.
  - Mutants killed: 2 in the change feed, 3 in the loop (one only after a stronger coalescing check) and 2 in the limits.
  - Results (`TestResults/2026-12-05/refactor-step7`):
    - domain 47;
    - infrastructure 8;
    - contracts 46;
    - calculator HTTP 12;
    - runtime 32, including real Podman;
    - acceptance 23 of 24 (the 1 is the unbound fallback scenario);
    - unit 26;
    - shell browser 10;
    - calculator browser 4;
    - integrated Chrome/HTTPS/Podman 1.
- Prior-art alignment step 7, part 2: ingress slice, thin host and required connection (2026-12-05).
  - `RuntimeOptions` with `RuntimeOptionsValidation`, checked at start-up.
    `RuntimeOptionsTests` covers 7 invalid configurations, which were red (the runtime started anyway) and are now refused, naming the setting.
    A valid configuration starts.
  - A smoke test of the executable configured through environment variables: without `Shell__Connection` it exits with the validation message; with it, the snapshot returns 200.
  - `ShellIngress` middleware and the `RuntimeHost` extensions; `Program` is 3 calls.
    The ingress is covered by the existing guard, routing and frame tests.
  - Deliberate difference: the frame CSP derives the widget domain from the shell origin instead of hard-coding `dev.localhost`.
    It is identical for the dev origin and now matches origin allocation.
  - The `RestartTests` race is fixed.
    The test stopped the runtime before the offline uninstall had removed the image tag.
    The runtime finishes an interrupted uninstall on its next start, because Podman removal uses `--ignore` and the catalog entry is deleted last.
  - Results (`TestResults/2026-12-05/refactor-step7b`):
    - domain 47;
    - infrastructure 8;
    - contracts 46;
    - calculator HTTP 12;
    - runtime 40, including real Podman;
    - acceptance 23 of 24 (the 1 is the unbound fallback scenario);
    - unit 26;
    - shell browser 10;
    - calculator browser 4;
    - integrated Chrome/HTTPS/Podman 1.
- Prior-art alignment step 8: aln gates and fresh evidence (2026-12-06).
  - Cleaner: no duplicated region of 3 or more normalised lines in the runtime projects.
    This used a local line-window check (`jb` no longer ships `dupfinder`, and `jscpd` through `npx` was not permitted); it flagged a planted copy.
    CRAP on combined coverage: 0 of 163 runtime methods above 30, highest 28 (`RuntimeOptionsValidation.Validate`); release validation at most 12.
  - Architect: `tools/architecture/dependency-rules.json` is a reviewed allow-list, not a seed.
    Domains depend only on contracts, adapters on their domain, and the host composes; no runtime project references a widget or spike.
    The checker reports no violations across the 6 committed projects, and flagged a planted domain → infrastructure edge.
    `tests/Runtime/Runtime.ArchitectureTests` (NetArchTest, 7 tests) enforces the same direction on the compiled assemblies, plus an IO-free domain.
    Planted IO and widget references each failed it.
    `AllocationPropertyTests` (CsCheck): ids round-trip their random bytes; distinct randomness never shares an origin, container or image; an origin keeps scheme and port.
    Planted port-dropping and upper-case mutants each failed it.
  - Defect found and fixed, a regression from step 6.
    During the full run, Podman briefly refused connections.
    Start-up reconciliation threw, and the host stopped (`BackgroundServiceExceptionBehavior.StopHost`), failing 4 runtime tests with `ObjectDisposedException`.
    `ReleaseMonitor` had survived Podman outages.
    `RuntimeLoopTests.AFailedStartUpReconciliationIsLoggedAndRetriedWithoutStoppingTheLoop` was red, then green.
    Start-up failures are logged and retried at the next trigger, and nothing is planned until start-up succeeds.
    Three hand-made mutants (failure treated as started, not logged, retry counted as a tick) were each killed.
  - Defect found and fixed, 2026-12-08: the runtime stopped with an unhandled `UriFormatException` ("Invalid URI") when Podman came back during start-up reconciliation while widget containers were still starting.
    `podman port` printed nothing for a container not serving yet, so the published address became `http://` and the health probe could not parse it.
    `PublishedAddress` now throws `InvalidOperationException` when there is no valid published address, which the health check already treats as unhealthy.
    `PodmanPublishedAddressTests` (real Podman, stopped container) was red, then green; all runtime test projects pass (15 acceptance scenarios skipped, as before the fix).
  - Hardener (Stryker.NET 4.16, `TestResults/2026-12-06/step8-hardener`):
    - `Runtime.Domain` (`Plan`, lifecycle, allocation, labels): 87.5% with 3 survivors and 3 uncovered, then 100%.
      New tests pin ordinal withdrawal order, a cleanup error over an earlier failure, and ownership labels.
      One equivalent mutant was removed by dropping a redundant default-port branch in `AllocationSettings.Origin`.
    - Release validation (`WidgetContractValidation`): 79.4% with 17 survivors and 11 uncovered, then 100%.
      A table test pins each single defect's exact code and message, plus port boundaries, mixed valid/invalid lists, a null manifest, null hosting and duplicate capabilities.
      One equivalent mutant (`Method ??
      ""`) was removed by rewriting the null check.
    - Out of step 8's agreed scope, recorded as a finding: the executor (`RuntimeAgent`, `RuntimeLoop`), measured against RH05–RH12 plus the fast runtime tests, scores 65.8% with 55 survivors.
      Most are log messages; the rest are behaviours that only the unbound scenarios specify: withdrawing during an install, cleaning up a failed install, cleanup failure, re-publishing after removal, and catalog phase writes.
      Those bindings will kill them.
  - QA (`TestResults/2026-12-06/step8-qa`): unit 26, shell browser 10, calculator browser 4, integrated Chrome/HTTPS/Podman 1, all passing.
    `RuntimeHardening.qa.md` is not yet fully automated; its remaining steps depend on the unbound scenarios.
  - Results (`TestResults/2026-12-06/step8-suites` and `crap-step8`):
    - domain 58;
    - infrastructure 8;
    - architecture 7;
    - contracts 77 (the working tree includes the calendar session's uncommitted `PresentationOriginTests`);
    - calculator HTTP 12;
    - runtime 41, including real Podman;
    - acceptance: 23 bound RH05–RH12 scenarios pass; the full project reports 52 scenarios pending (no bindings yet, RH01–RH04 and RH13–RH18), plus the Playwright-covered fallback.
- Remaining runtime-hardening bindings and AC-20 (2026-12-06).
  - Bound in Reqnroll: RH01–RH04 (`InstallationSteps`), RH13 against a real loopback HTTP widget backend, RH14, RH15 and RH18 through the real host with simulated containers, and the RH17 history scenario. 60 scenarios pass.
  - The 15 shell-behaviour scenarios (RH16, RH17 docking and inspection, RH11 fallback) are tagged `@shell-suite`.
    They are reported as skipped, naming the shell unit and Playwright tests that verify them, which is their agreed boundary.
    Three bridge unit tests were added for the gaps: unrelated command id or page-initiated request, no credential in the message, and a delayed acknowledgement for a different action.
  - Red, then green (`TestResults/2026-12-06/bind-*-red`, `bind-*-green`):
    - duplicate widget ids replaced the installed widget, and two simultaneous duplicates both installed (AC-20).
      Ids are now claimed atomically per release folder.
    - a failed release was retried after a restart.
      Rejections are now stored in the catalog (`rejections` table) until the folder is removed.
    - the readiness deadline reported "A task was canceled".
      It now reports "Widget did not become ready within 50 s of activation".
    - a container start completing after withdrawal was logged as "Container started".
      Activation now stops at the cancellation.
    - a caller cancelling after dispatch left no outcome.
      It is now logged as unknown.
  - Scenarios that passed on first binding were checked with planted faults, each of which failed them: no mutation-origin check, credential forwarded to the widget, connection not required, and three in the shell bridge.
  - Gates (`TestResults/2026-12-06/bind-gates`): CRAP 0 of 215 runtime methods above 30; no duplicated region of 3 or more lines after factoring the catalog's statement execution.
  - Not run: Stryker on the executor (`RuntimeAgent`, `RuntimeLoop`, `Containers`, 305 mutants) was stopped by Claude Code because the machine was low on memory.
    The step 8 executor score (65.8%) has not been re-measured.
  - Results (`TestResults/2026-12-06/bind-all`):
    - contracts 77;
    - domain 58;
    - infrastructure 9;
    - architecture 7;
    - calculator HTTP 12;
    - runtime 41, including real Podman;
    - acceptance 60 passed, 15 skipped (`@shell-suite`);
    - unit 29;
    - shell browser 10;
    - calculator browser 4;
    - integrated Chrome/HTTPS/Podman 1.
- Remaining (alignment steps 7–8): ~~push change feed, ingress slice and thin host;~~ ~~the remaining Reqnroll bindings and aln gates.~~ The aln gates are done (2026-12-06).
  ~~Still remaining: the Reqnroll bindings for RH01–RH04 and RH13–RH18, and AC-20 (duplicate widget ids across folders).~~ Done 2026-12-06 (above).
  Still remaining: re-measuring executor mutation testing.
  ~~Limitation: the shell origin is fixed per container at creation.~~ This limitation still holds.

### Baseline before hardening — 2026-12-05

Fresh retained runs in `TestResults/2026-12-05/first-shell-final-02`: 18 calculator HTTP cases and 20 runtime cases pass; OpenCover collected; zero methods above CRAP 30.
The final real Chrome/Podman HTTPS scenario passes in the same folder.
`first-shell-final-01` retains all nine passing shell browser cases, the passing calculator browser case and TypeScript build.
`first-shell-launch/smoke.json` records the F5 preparation/configured executable, URL matching, trusted HTTPS, session bootstrap and empty-shell smoke check; actual VS Code F5 was not automated.

These results cover the initial implementation, including the superseded shared-state calculator.
Revised AC-10, the new runtime architecture and the full aln gates remain incomplete.
[First Shell Hardening](../vault/First%20Shell%20Hardening.md) records verified findings and outstanding decisions.
No hardening implementation has started before agreement of its open behavior.

### Earlier incremental evidence

Partial evidence (2026-12-05): `dotnet test tests/Calculator/Calculator.Tests --settings coverage.runsettings --collect:"XPlat Code Coverage"` passes 16 cases, including AC-9/10 backend arithmetic/Clear and AC-2 manifest.
`CalculatorHttpTests` records the cases.
Real arithmetic, Clear/error, input and manifest red/green TRX files are retained in `TestResults/2026-12-05/first-shell-01` and `first-shell-02`.
Calculator CRAP check: zero methods over 30.

`dotnet test tests/Runtime/Runtime.Tests` passes eight public HTTP/real-folder cases; `RuntimeHttpTests` covers guards/empty registry and `ReleaseValidationTests` covers incomplete publication and invalid hashes (partial AC-1/3/8/15).
Red and corrected green evidence: `first-shell-03` and `first-shell-04` beneath the same dated results root.
Initial validation green attempt failed because InvalidDataException escaped the worker; corrected run passes.

~~All remaining behavior, TypeScript/browser gates and integrated criteria remain unverified.~~ Superseded by the fresh baseline above.
Baseline checks do not establish the hardening criteria or completion of the feature's revised intent.

## Usage guide

[Shell Usage](../vault/Shell%20Usage.md) distinguishes planned and verified behavior.
