# Runtime hardening QA procedure

Review artifact, 2026-12-05. This describes expected behavior. ~~Not a completed run.~~ Automated 2026-12-06; see the automation status at the end.
Use the [hardening design](../../../docs/decisions/first-shell-hardening.md) and
[feature agreement](../../../docs/features/first-shell-scenario.md). The goal is to
start, use and stop many independent widgets without breaking the ecosystem.
Calculator arithmetic and its stateless backend have a separate acceptance stage.

## Preparation

Use a fresh test-owned approved folder, persistent installation store and cache,
an explicitly configured Podman connection, and the existing trusted development
certificate. Keep the same store/cache for restart checks. Prepare complete
releases with distinct identities and internal ports 8080, 9090 and 3000, plus a
controllable widget that can pause replies, fail readiness and count capability
invocations. Keep one unrelated container and one labelled as owned by a different
runtime as cleanup sentinels. Record all resource identities before starting.
Never change trust or delete resources outside this test's ownership. A test
control profile must provide missed-watch-event, delayed-operation and cleanup
failure controls; these are verification facilities, not shell product features.
Record the run in a fresh dated evidence directory that later runs cannot overwrite.

## Numbered procedure

1. Start with no installed releases. Open the shell using ordinary HTTPS and its
   session credential. Confirm the widget list is empty, home works and developer
   tools can be opened. Confirm no certificate warning or validation bypass.
2. Put the first image into an arbitrary approved folder without its declaration.
   Wait through two five-second safety rescans. Confirm no installation appears.
   Publish the release declaration last. Observe detection and installation
   progress; contributions stay unusable until readiness and manifest validation.
   Confirm Ready within 60 seconds under the healthy local setup. Verify exactly
   one entry uses the declared widget identity, never the folder name. Inspect
   timestamped hash-before-copy, hash-after-copy, import and readiness records.
3. Install a second widget with a different internal port. Open both widgets.
   Confirm each origin is separate from the shell and the other widget, and each
   route reaches the correct widget. Record installation identities, container
   identities, origins and assigned host ports. Confirm all are distinct where
   appropriate, with opaque installation identities independent of folder names.
4. Publish another complete release with the first widget's identity in a new
   folder. Confirm duplicate rejection is diagnosable without a second installed
   entry, without changing the original resources or usability. Delete only the
   rejected folder and confirm the original remains ready. Repeat simultaneous
   duplicate discovery in an otherwise fresh test area: exactly one may install.
5. Exercise separate invalid releases: wrong hash, changed copy, missing image,
   link instead of regular file, invalid identity/port, unsupported contract and
   mismatching served manifest. Confirm no usable contributions, diagnosable
   failure and no running container from each attempt. Leave one failure through
   two safety rescans and restart: it must not activate again. Remove and republish
   a corrected folder to demonstrate explicit recovery.
6. With a healthy widget installed, delete just its image, then in a separate
   repetition just its declaration. Keep the folder. Confirm an invalid release
   report while the running widget remains usable. Restart in the missing-file
   condition: the known healthy container is reused rather than uninstalled.
7. Record a healthy installation's identifiers and runtime ownership identity.
   Stop and restart only the runtime with its existing store/cache. Confirm the
   same container is reused and probed, identifiers/origin are preserved and no
   duplicate container appears. Confirm the store concerns installation and
   resource metadata; no widget user state has been introduced.
8. Stop an installed container externally while its release remains approved.
   Restart the runtime, then wait through two safety rescans. Confirm Unavailable,
   disabled entries, preserved stopped container and no replacement or restart.
   Start that same container externally. Confirm health recovery restores the
   same installation without reinstall. Separately hold a running container's
   readiness replies during restart; it stays unavailable until replies resume.
9. Stop the runtime and delete one installation's owned container, retaining its
   approved folder and intact cache. Restart. Confirm cache revalidation, one
   replacement with the declared internal port and a free assigned host port,
   preserved installation identity/origin, and readiness gating. Repeat with a
   missing cache, altered archive and mismatched cache metadata: each must produce
   visible failure and no replacement, including after subsequent rescans.
10. Stop the runtime and delete an entire approved release folder. Repeat with
    its known container running, stopped and missing. Restart each time. Confirm
    uninstall and cleanup of remaining owned container/tag/cache rather than
    restoration from cache. Confirm no contributions remain.
11. Create an orphan carrying this runtime's ownership label but absent from the
    catalog. Restart. Confirm only that orphan is removed; the other-runtime and
    unlabelled sentinel containers are untouched even if similarly named. Use a
    prepared record referring to an unowned sentinel: confirm visible ownership
    failure without adoption, stopping or deletion of the sentinel.
12. Interrupt activation after owned container creation but before readiness is
    recorded. Restart with the same approved release/store/cache. Confirm the
    created container is reconciled and probed, never duplicated. Repeat removal
    while container creation is delayed: after releasing the delay, confirm cleanup
    and no late running container or ready entry.
13. Install 24 distinct releases, eight on each declared internal port. Confirm
    distinct installation identities, origins and assigned host ports and correct
    routing for every widget. Hold health replies with the health concurrency
    limit set to four: at most four probes run simultaneously, and every widget
    is eventually checked after releasing replies. Stop/remove one widget and
    confirm the others retain their allocations and remain usable.
14. Publish a release while delivery of its folder event is suppressed. Confirm
    the next five-second safety rescan detects it. Hold another widget's readiness
    replies while removing a healthy release: discovery/removal must not wait for
    the held readiness deadline.
15. With live registry updates connected, remove an entire release with its view
    open. Confirm contributions vanish and view returns home within seven seconds;
    cleanup may finish afterward, with progress visible in developer tools. Repeat
    while live updates are disconnected: confirm five-second fallback checks and
    visible removal within twelve seconds. Reconnect and confirm the current
    registry, with no duplicate contributions.
16. Leave one live observer unread while another reads normally. Generate 100
    availability changes. Confirm bounded pending delivery, continued healthy
    observer updates and continued lifecycle work. Reconnect the slow observer and
    confirm the current registry. Disconnect observers repeatedly; confirm their
    registrations are released. With a stable registry, observe two rescans and
    confirm no extra registry-change events are emitted.
17. Make a widget unresponsive with its view open. Confirm disabled entries and
    Unavailable view while the shell and another widget work. Attempt a capability
    call: confirm explicit unavailable rejection before dispatch. Restore health
    and verify recovery without reinstall and no queued/retried call.
18. Hold a capability call before dispatch, cancel it and release the hold.
    Confirm no widget invocation immediately or after two rescans. Separately hold
    the reply after dispatch and cancel the caller; repeat with deadline expiry.
    Confirm cancellation reaches pending work, recorded outcome is unknown, never
    successful/unavailable, and no retry occurs. A cancelled connection need not
    receive a response; inspect diagnostic outcome and the widget's action count.
    Release the reply and wait two rescans: exactly one action must have occurred.
19. Inject import, post-container-creation, readiness and manifest-validation
    failures individually. Confirm a diagnosable failed installation, no usable
    contributions and cleanup of owned partial resources/unvalidated copies.
    Existing healthy widgets and sentinels remain untouched. Inject one cleanup
    failure during uninstall: contributions remain absent and the failure/resource
    is visible. Clear the fault and restart; confirm remaining owned cleanup.
20. Attempt protected runtime operations with absent/wrong credentials, foreign
    host and widget-origin mutation. Confirm rejection before effects. From an
    embedded widget attempt shell credential access and lifecycle control: confirm
    isolation, no credential leak and no exposed container socket/host command API.
    Restart with no configured container connection: confirm configuration failure
    rather than an implicit connection to the spike environment.
21. Open two independent calculator presentations. Invoke the shell's declared
    Clear action for one: confirm that view model alone resets and a correlated
    exact-frame/origin acknowledgement completes the action. No backend Clear
    gesture should be dispatched. Close or make the target view unavailable:
    confirm action disabled and no queue. Send foreign-window/origin, undeclared,
    wrong-request/command, unsupported-version and page-initiated messages: confirm
    refusal without authority leakage. Withhold acknowledgement for three seconds:
    confirm outcome unknown, no retry and no late completion of a different action.
22. Inspect developer tools through install, failure, action and removal. Confirm
    identity/title/version/origin/state, resource identities, release path, manifest,
    contributions and timestamped outcomes. Toggle, pop out, dock, close/reopen and
    refresh: one tools surface, session preference preserved and refresh docked.
    Focus/hover markers for entries, commands and frame boundaries. Verify expected
    metadata, surrounding click-through and marker removal when tools close.
23. Repeat the integrated empty → install → calculate → remove journey in ordinary
    Chrome using Podman and trusted HTTPS. Retain arithmetic as a separate
    calculator criterion, and run shell browser regressions against a stub runtime
    for deterministic pop-out, overlay, bridge and disconnect behavior. Complete
    TypeScript build, runtime/calculator public tests and the full runtime gauntlet.
    Record actual commands/results with current revisions; existing baseline runs
    do not establish hardening completion. Finally remove only test-owned resources
    and verify sentinels and certificate trust remain unchanged.

## Evidence boundaries

Most orchestration/fault cases bind through runtime public behavior with fakes at
container, release-source, probe, clock and notification boundaries. Keep actual
release-file, SQLite restart, Podman allocation/ownership and HTTP/SSE integration
proofs, plus the ordinary-browser journey. Bounded work and no late dispatch need
instrumented edge observations; UI screenshots alone cannot establish them.
Do not count missing bindings, skipped scenarios or setup failure as red behavior
evidence. Mutate lifecycle decisions and release validation at unit and acceptance
seams; preserve CRAP ≤ 30, duplication and inward-dependency checks separately.

## Automation status — 2026-12-06

Each numbered step now runs as executable tests. The procedure above stays the
manual acceptance bar; this table says where each step is automated.

| Step | Automated by |
| --- | --- |
| 1 | `Installation.feature` "The shell starts without widgets" (runtime snapshot); Playwright `empty.spec.ts`; RH15 TLS scenario |
| 2 | "Complete publication activates a widget only after readiness"; "An incomplete publication is ignored…"; "Folder names do not create phantom widget identities" |
| 3, 13 | `Reconciliation.feature` RH09 scenarios; RH12 health bound |
| 4 | "A duplicate identity cannot replace…"; "Simultaneous duplicate publications…" (AC-20) |
| 5 | "Invalid publication cannot activate" (8 defects); "Failed installation requires removal and republication" |
| 6 | "Partial release deletion…"; RH07 "A missing release file after restart…" |
| 7–12 | `Reconciliation.feature` RH05–RH08; real Podman `RestartTests`, `PodmanOwnershipTests`; RH14 "Removing a release during activation…" |
| 14–16 | RH10–RH12 scenarios; step 15's live removal by "Removing the entire release uninstalls…"; the fallback half by Playwright `lifecycle.spec.ts` |
| 17–18 | RH04 "Readiness loss and recovery…"; RH13 scenarios against a real HTTP widget backend |
| 19 | RH14 "Installation failure cleans up only its owned partial resources" (4 stages); "Cleanup failure remains visible…" |
| 20 | RH15 scenarios through the real host; RH18 |
| 21 | `@shell-suite`: Shell.Unit bridge and workspace tests, WidgetSdk.Unit, Playwright `commands.spec.ts` |
| 22 | RH17 history through the real host; `@shell-suite`: Playwright `tools.spec.ts`, `inspection.spec.ts` |
| 23 | Playwright `integrated.spec.ts` (real Chrome, HTTPS, Podman), calculator browser suite |

`@shell-suite` scenarios are reported as skipped by the Reqnroll run, naming the
shell tests that verify them, because the agreed test boundary for shell behaviour
is the shell suites. Evidence: `TestResults/2026-12-06/bind-all`.
