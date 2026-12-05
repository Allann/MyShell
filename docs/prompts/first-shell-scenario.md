# Prompt: first real shell scenario (browser shell + calculator widget)

Status: prompt for a future session, written 2026-12-05. It does not itself
authorize implementation: discovery must finish and the owner must confirm the
feature spec first, as `AGENTS.md` requires.

---

You are implementing the first real (non-spike) scenario of the MyShell widget
ecosystem in `M:/myshell`. Follow `AGENTS.md` and
`.agents/skills/feature-delivery/SKILL.md` exactly. They override anything below.

## 1. Read first

- `docs/vault/Project Goal.md`, `Ecosystem Map.md`, `Shell.md`, `Browser Shell.md`,
  `Shell Contributions.md`, `Widget Availability.md`, `Widget Distribution.md`,
  `Security and Isolation.md`, `Events and Commands.md`, `Status Guide.md`.
- Spike evidence: `docs/vault/Spike Evidence Review.md`,
  `Browser Runtime Spike Usage.md`, `Validation Spike Usage.md`,
  `docs/features/browser-runtime-feasibility.md`,
  `docs/features/remaining-stack-validation.md`.
- Spike code is **reference material only**: `spikes/Browser.Runtime`,
  `spikes/Browser.Shell`, `spikes/Release.Agent/FolderInstaller.cs`,
  `spikes/Podman.Runtime`. Do not reference spike projects from production code.
  If you reuse an idea, write it again test-first.

If any vault note now contradicts this prompt, the vault wins. Stop and ask the
owner one focused question.

## 2. Goal fit

The project goal is to let people start, use and stop any number of widgets in one
ecosystem without breaking the shell. This scenario proves three things:
- the shell is useful with zero widgets;
- widgets arrive and leave while the shell runs;
- developers can see what the ecosystem is doing.

Later work builds on all of these.

## 3. Owner's requested scenario

1. A browser shell.
2. A calculator widget.
3. Run the shell empty. While it is running, add the calculator to the install
   folder; it appears in the shell.
4. Remove the calculator from the folder; it disappears from the shell.
5. A developer-tools sidebar shows widget details and interactions.
6. With dev tools shown, a click-through overlay marks widget parts with a small
   **?** icon. Its popover/tooltip shows details that are normally hidden (id, etc.).

## 4. Decisions already agreed (2026-12-05)

- **Presentation:** web shell first, run in a normal browser. An Electron wrapper
  around the *same* shell is the next slice and is **out of scope** here. Shell
  code must not depend on any wrapper.
- **Contribution contract (minimum):** each widget serves a manifest at a fixed
  path on its own origin. It declares:
  - identity: `id`, `title`, `version`;
  - views: each becomes a sidebar entry plus a page the widget serves, embedded
    by the shell;
  - commands: `id`, `title`. The shell lists them and disables them while the
    widget is unavailable.

  Deferred: menus, status items, settings, keybindings, commands with arguments
  or results.
- **Install folder content:** a widget release is its manifest plus a container
  image archive. A host-side runtime notices it, imports the image into Podman,
  starts it, and the shell shows the widget once it actually responds as ready.
- Existing rules still apply:
  - each widget UI runs on its own origin;
  - commands to unavailable widgets fail or are disabled and are never queued;
  - a running container is not proof of readiness;
  - lifecycle APIs are narrow, authenticated and origin-checked;
  - no raw container API is exposed to the browser.

## 5. Open questions. Grill the owner one at a time before writing the spec

For each question, give the recommendation and its tradeoff, wait for the answer,
and record decisions in the vault as they are made. Defaults below are
**proposals**, not agreements.

1. **Install vs approved folder.** Proposed: reuse the verified release format.
   `release.json` is published last as the completion marker, beside `image.tar`,
   with a SHA-256 check before and after a local copy. Confirm whether the owner's
   "install folder" is this approved folder, and whether only allow-listed widget
   ids are eligible.
2. **Start on install.** Proposed: installing starts the widget automatically. The
   shell shows it as *Starting* immediately on detection and enables it at
   *Ready*. Note: `Widget Availability` records automatic startup as undecided.
3. **Removal semantics.** Proposed: deleting the release folder means uninstall.
   The runtime stops and removes the container and its image tag, and the shell
   removes the widget's entries. Questions to settle:
   - what happens to data volumes;
   - what happens to an open view: proposed, it is replaced by a "Calculator was
     removed" placeholder and the shell stays usable;
   - whether a partial delete is treated as removal.
4. **Timeliness.** Proposed targets: the widget appears within N seconds of a
   complete release (image import dominates), and disappears within 2 s of
   removal. Choose the detection mechanism: folder polling or a watcher with
   rescan. Choose how the shell is updated: server-sent events with a polling
   fallback was proposed in `Stack Recommendation`.
5. **Calculator behaviour.** Proposed:
   - `+ − × ÷`, decimal input, clear;
   - divide-by-zero shows an error;
   - evaluation happens in the widget **backend**, reached over HTTP from its own
     UI, so it is testable headless (project goal);
   - one contributed command, "Clear calculator";
   - no persisted state.
6. **Command execution route.** Proposed: shell → runtime (authenticated) → the
   widget's declared command endpoint. A timeout returns a distinct
   "outcome unknown" result, not the same 409 as "unavailable". This lesson comes
   from the spike review.
7. **Dev-tools sidebar.** Proposed contents for each widget:
   - id, title, version, origin;
   - state (detected / importing / starting / ready / unavailable / removing / removed);
   - container and image names, release path;
   - raw manifest, contributions.

   Plus a timestamped interaction log: release detected, hash checked, imported,
   started, ready, command invoked and its result, removed, errors.

   How it opens: a shell toggle, remembered for the session. Should it be always
   available, or only in development builds?
8. **Overlay.** Proposed:
   - while dev tools are open, a `pointer-events: none` layer places a focusable
     **?** marker on each contributed element: sidebar entry, command, view frame;
   - hover or keyboard focus shows a popover with widget id, contribution id and
     kind, origin, version and state;
   - everything else stays clickable.

   Constraint: widget pages are cross-origin, so the shell can mark only the
   frame boundary, never elements inside a widget's page. Confirm this is
   acceptable, or whether widgets should opt in to their own markers later.
9. **Where code lives and naming.** Proposed: new `src/` and `tests/`
   projects, for example:
   - runtime host (C#/.NET 10, YARP);
   - shell (TypeScript/React/Vite);
   - calculator widget (C# backend plus web UI, in a container).

   Use the existing pinned SDK and Podman `myshell-spike` connection.
10. **HTTPS and identity.** Proposed: reuse the already-trusted ASP.NET development
    certificate for `*.dev.localhost`, as in the current spikes; never modify
    trust in tests. Keep the session bearer token and origin/host guards.
11. **Test boundaries.** Proposed:
    - (a) calculator backend over HTTP, headless;
    - (b) runtime public HTTP/SSE API with a real release folder and real Podman;
    - (c) shell UI in Playwright against a stubbed runtime, for states, dev
      tools and overlay;
    - (d) one real Chrome end-to-end scenario: empty → drop release → appears →
      calculate → remove → disappears, with ordinary TLS validation.
12. **Explicit exclusions.** Proposed exclusions:
    - Electron;
    - updates and replacement of an installed version;
    - multiple runtimes or remote shells;
    - widget-to-widget sharing;
    - events and broker;
    - production identity and certificates;
    - startup at logon.

    Confirm.

Then summarise the whole agreement, get **explicit** confirmation, and write
`docs/features/first-shell-scenario.md` from the feature template. Give it stable
criteria (`AC-1`…), test boundaries, and the owner's confirmation quoted accurately.

## 6. Implementation rules (after confirmation only)

- Work one acceptance behaviour at a time:
  1. write a test with independently derived expectations;
  2. run it and see it fail for the right reason;
  3. write the minimum code to pass;
  4. re-run it;
  5. update the usage guide.

  Setup or compile failures do not count as red.
- Suggested slice order:
  1. calculator backend (headless);
  2. manifest serving;
  3. runtime release detection and validation;
  4. import/start/ready;
  5. widget registry API and change stream;
  6. empty shell;
  7. dynamic appear/disappear;
  8. embedded view and command enable/disable;
  9. removal;
  10. dev-tools sidebar;
  11. overlay;
  12. real Chrome end-to-end.
- Avoid known spike weaknesses (`Spike Evidence Review`):
  - propagate request cancellation through runtime operations;
  - distinguish "unavailable" from "outcome unknown";
  - verify absence of effects by re-reading state after enough time has passed,
    not immediately;
  - add at least one failure-injected cleanup test;
  - write test evidence to dated folders under `TestResults/` that later runs
    cannot overwrite.
- Tests clean up only their own containers, image tags, folders and volumes. Never
  prune unrelated resources or change certificate trust.
- Collect C# coverage (OpenCover) and CRAP scores (threshold 30), the TypeScript
  build, and Playwright results. Never report an unrun test as passing.

## 7. Documentation

- Write a usage guide `docs/vault/Shell Usage.md` (title-case filename, `status`
  and `status_date` properties). Cover prerequisites, real commands, the scenario
  walkthrough with expected results, dev tools and overlay, limits and recovery.
  Link it from `Usage Index.md` and the feature spec.
- Update `Shell.md`, `Shell Contributions.md`, `Widget Availability.md` and
  `Widget Distribution.md` with verified behaviour and dated statuses. Strike
  through superseded lines; do not delete them.
- In the spec, record a criterion-to-test map, the commands run, actual results
  and dates. Mark anything unverified as incomplete.

## 8. Done means

- Every agreed criterion passes in a fresh run on the current code.
- The real Chrome scenario passes.
- Specs, usage guide, vault notes and actual behaviour agree.

Report what changed, the verification results, and remaining limits. Do not call
it complete otherwise.
