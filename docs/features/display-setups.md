# Display setups

Status: In progress — 2026-12-10. The owner said "yes, confirmed, proceed to implementation" on 2026-12-10.
AC-1 to AC-14 are implemented and their automated tests pass; AC-15, the owner's manual check, is pending. One edge case was decided during implementation and awaits the owner's confirmation (see "Decided during implementation").

## Problem and outcome

The [spatial workspace](spatial-workspace.md) assumed monitors sit side by side at the same height, and it kept a single arrangement per browser.
The owner moves between home, work and hot-desk setups. At home a large laptop screen sits below two externals, and the owner wants the workspace on the two externals only.
Today the laptop counts as covered, the work area lands across the externals' bezel, and every new widget view is pushed into a side band at the stacking scale.
This feature makes the spatial workspace work on any monitor arrangement without asking the user anything. It remembers each widget window's place per display setup, as Windows does for its own display configurations.
This advances the [Project Goal](../vault/Project%20Goal.md): widgets can be used together across real-world desks, and each one returns to where the user left it.
The discovery questions and answers are in [the prompt brief](../prompts/monitor-topology-rules.md).

## Agreed scope

Owner confirmation on 2026-12-10 of the summary of decisions 1–9 in the brief: "yes, confirmed, proceed to implementation".

Included:

- A **display setup** is recognised silently. With exact monitors, it is the set of monitor models (labels) and physical sizes and their arrangement into rows. Small offsets, listing order and display scaling are ignored, and identical hot desks share one setup. Without exact monitors, it is the current screen's physical size and whether the desktop has several screens.
- Each setup has its own saved arrangement of widget windows. A setup seen for the first time starts with every view closed.
- **No user interaction for setups.** There are no prompts, monitor pickers, setup screens or hints. **Detect monitors exactly** and the Classic stretch hint are removed. MyShell does not save, suggest or restore the browser window's own location; the user or their window manager places it.
- Chrome's window-management permission is requested on the next click inside the shell, only after the window first covers several monitors and only while the permission is undecided. Chrome shows its own prompt; MyShell shows nothing. Blocked: the estimate is used silently.
- Coverage, workspace row, work-area choice, visible parts and triggers as in AC-4 to AC-7.
- Ultrawide rules and first use stay as in the spatial workspace's AC-1.
- Widget windows: never-opened views start closed with no page loaded. Views open or minimised when last used in this setup reappear at the same place, size and scale. Closed views stay closed.
- When the shell stops covering a monitor, that monitor's windows move into the nearest remaining side band at the position matching their scale. Work-area windows follow the work area.
- Spatial uses Classic's theme.

Rules and constants:

- Covered: overlap of at least a quarter of the monitor's width and a quarter of its height.
- Same row: two monitors' vertical extents overlap by more than half of the shorter one's height.
- Settle delay: 500 ms of unchanged screen facts after an event.

Excluded:

- Restoring the browser window's location, and any spanning by MyShell itself (a page cannot move its own window).
- Syncing setups across browsers or devices, which waits for the persistence decision in [Backend Engineering Standards](../vault/Backend%20Engineering%20Standards.md).
- Starting or stopping widget containers. The runtime keeps that lifecycle; this feature concerns only windows.
- Spatial layouts across vertically stacked monitors.

Evidence still to collect: the owner's probe (section 6 of the brief) on the home setup. The unit fixtures use the Windows physical values measured on 2026-12-10 at scale 1 and assumed labels, and will be replaced with the probe's real values.

## Acceptance criteria

- AC-1 Setup recognition: arrangements are saved per display setup. With exact monitors, two setups are the same when they have the same monitor labels and physical sizes in the same rows, in the same order. A few pixels of offset, the listing order and display scaling do not matter. Without exact monitors, the setup is the current screen's physical size and whether the desktop is extended. A new setup starts with every view closed.
- AC-2 No interaction: there is no **Detect monitors exactly** command, no Classic stretch hint, and no setup prompt or screen. Window places are saved automatically when windows and views change.
- AC-3 Permission on the next click: with the window-management permission undecided and the window covering two or more monitors (estimated), the next pointer press inside the shell requests exact monitors, and Chrome shows its own prompt. Granted: exact monitors are used. Blocked: the estimate is used and no further request is made. With the window on one monitor, no press requests it. An already granted permission is used without any press.
- AC-4 Coverage and row: with exact monitors, a monitor is covered only when the page area overlaps at least a quarter of its width and a quarter of its height. The workspace is the covered monitors in the same row as the covered monitor with the largest overlap; monitors above or below are ignored. A one-monitor workspace gives Classic under Auto. Example (home): spanning both externals, Spatial on the two externals with the laptop ignored. Mostly over the laptop and one external: Classic.
- AC-5 Work area: odd number of workspace monitors, the middle one; even number, the one with the largest overlap, with the one nearest left of centre winning an exact tie. The primary monitor plays no part.
- AC-6 Visible parts: the work area, menu bar and dock lie within the visible part of the work-area monitor. A side window is kept within the visible part of the monitor it is on; a drop or saved place that would fall off-screen is nudged into view.
- AC-7 Triggers: screen facts are re-read only on events: resize (maximise, restore and Snap included), full-screen change, return from being hidden, display-scaling change, and Chrome's current-screen and screens changes when exact monitors are used. Nothing is polled. Layout and zones change only after the facts have been unchanged for 500 ms. A window moved without any of these events does not change layout.
- AC-8 First use and ultrawide: a window on one ordinary monitor shows Classic; an ultrawide in F11 shows Spatial and leaving F11 returns to Classic, as before.
- AC-9 New views start closed: a view with no saved place in the current setup is closed when its widget appears, including the first time Spatial is shown. Its page is not loaded and it is available from the dock. Opening it puts it in the centre at the default size.
- AC-10 Saved places return: a view that was open or minimised when last used in this setup reappears in the same state, place, size and scale when its widget appears again. It is never shown at the stacking scale or full size first. A widget that disappears keeps its windows' saved places.
- AC-11 Closed views: a view the user closed stays closed when its widget appears again, with no page loaded. Opened from the dock (click or view list), it returns to its saved place, size and scale.
- AC-12 Changed zones within a setup: work-area windows follow the work area, keeping their size and relative position, nudged to fit. Side windows on a monitor still in the workspace keep their place on that monitor. A side window whose monitor left the workspace, became the work area, or no longer has a band on that side moves into the nearest remaining side band, at the position where the band's curve gives its scale. It is then nudged only vertically to avoid overlapping other side windows. An edge icon moves to the outer strip on its side, or to the remaining strip. These new places are saved; old places are not restored later.
- AC-13 Theme: the spatial layout uses Classic's theme: page background, text colour, surfaces, borders, buttons and accent colour are the same in both layouts.
- AC-14 Migration: an arrangement saved before this feature becomes the arrangement of the first setup the spatial layout is shown in.
- AC-15 Manual acceptance: the owner checks the home setup (two externals above the laptop) with exact monitors, including stretching across the externals, narrowing to one, and reloading.

## Decided during implementation (to confirm with the owner)

- 2026-12-10, carry-over on first exact detection: when the permission is granted mid-session, the setup changes from the estimated one to the exact one. Under AC-1 that exact setup is new, so the window opened by the very click that triggered Chrome's prompt would vanish. Instead, a setup not seen before keeps the windows in use when exact monitors first replace the estimate. Every other first-seen setup still starts with every view closed.
- 2026-12-10, outer edges: page area beyond the outer monitors is off-screen, so side bands and icon strips start at the outer monitors' edges (follows from AC-6; found by the browser test for AC-6).

## Test boundaries

- Unit tests (Node's test runner) in `tests/Platform/Shell.Unit` on the pure modules:
  - `screens.ts`: coverage, rows, work-area choice, layout choice, setup identity and when to request permission;
  - `zones.ts`: zones from the workspace monitors and visible parts;
  - `arrangement.ts`: new, saved and closed views, reopening, and refitting changed zones.
- Browser tests (Playwright) in `tests/Platform/Shell/spatial.spec.ts`. They fake the window position, screens, permission and `getScreenDetails`, and dispatch screen events.
- Changed criteria in the [spatial workspace specification](spatial-workspace.md) are struck through there and point here.

## Verification

Run on 2026-12-10 in `src/Platform/Shell`:

- `npm run build` (type check and production build) passes.
- `npm run test:unit`: 106 tests pass, including 73 spatial unit tests in `tests/Platform/Shell.Unit/spatial*.test.ts`.
- Playwright, run with a local copy of the project config that sets `channel: 'msedge'`, because Chrome is not installed on this machine: 46 pass, 1 skipped (the real-runtime `integrated.spec.ts`) and 2 fail. All 36 tests in `spatial.spec.ts` pass. The 2 failures are in `tools.spec.ts` (developer tools), and they also fail on commit 042e167 without this feature's changes. Its Calendars fixture is spread from the calculator fixture, so both widget articles contain "owned-calculator". Not changed here.
- Red steps observed: each behaviour's tests failed before its code (AC-1, AC-3 to AC-6, AC-9 to AC-12 and AC-14 in unit tests; AC-1 to AC-5, AC-7 and AC-13 in browser tests). Each regression test failed without its fix.

| Criterion | Browser tests (`spatial.spec.ts`) | Unit tests |
| --- | --- | --- |
| AC-1 Setup recognition | Setups AC-1 | `spatialScreens` (four AC-1 tests), `spatialSetups` |
| AC-2 No interaction | Setups AC-2 | — |
| AC-3 Permission on the next click | four Setups AC-3 tests: press, blocked, one monitor, already granted | `spatialScreens` AC-3 |
| AC-4 Coverage and row | two Setups AC-4 tests (home setup) | `spatialScreens` (four AC-4 tests) |
| AC-5 Work area | Setups AC-3 and AC-5; AC-6 "a side with no monitor" | `spatialZones` (two AC-5 tests) |
| AC-6 Visible parts | AC-6 "a side with no monitor" (outer edges) | `spatialZones` (two AC-6 tests and the outer-edge regression) |
| AC-7 Triggers | Setups AC-7; spatial AC-1 leaving F11 | — |
| AC-8 First use and ultrawide | spatial AC-1 tests | `spatialScreens` |
| AC-9 New views start closed | two Setups AC-9 tests | `spatialArrangement` (two AC-9 tests) |
| AC-10 Saved places return | Setups AC-10; spatial AC-16 reload | `spatialArrangement` AC-10 |
| AC-11 Closed views | Setups AC-11; spatial AC-15 | `spatialArrangement` AC-11 |
| AC-12 Changed zones | spatial AC-16 | `spatialArrangement` (eight AC-12 tests, including the return-point regression), `spatialWindowing`, `spatialDock` |
| AC-13 Theme | Setups AC-13 | — |
| AC-14 Migration | Setups AC-14 | `spatialSetups` AC-14 |
| AC-15 Manual acceptance | pending: the owner checks the home setup | — |

Defects found and fixed during implementation, each with a regression test:

- A window moved into a band by a zone change kept its old work-area return point (unit test "AC-12 regression").
- Side bands and icon strips were drawn on page area beyond the outer monitors (unit test "AC-6 regression", browser test AC-6).

Environment note: during the work, `src/Platform/Shell/node_modules` lost several packages (`react`, `@playwright/test`) at 12:23. No command run in this task touches it; `npm install` from the lockfile restored them.

## Usage guide

[Spatial Workspace Usage](../vault/Spatial%20Workspace%20Usage.md), section "Display setups".
