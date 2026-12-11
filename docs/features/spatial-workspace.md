# Spatial workspace

Status: In progress — 2026-12-08. The owner said to proceed on 2026-12-08. Parts of AC-4 to AC-7 and AC-14 to AC-17 were changed on 2026-12-10 by the agreed [Display setups](display-setups.md) feature.
AC-1 to AC-19 are implemented and their automated tests pass; AC-20, the owner's manual check, is pending.

## Problem and outcome

On ultrawide and multi-monitor setups, the shell's single-view layout uses a small part of the screen and shows one widget at a time.
The spatial workspace shows many widget views at once, live, arranged by where the user puts them: a work area for focused work, side bands where windows shrink but stay usable, and edge icons.
This advances the [Project Goal](../vault/Project%20Goal.md): people can visibly use any number of widgets together, and a widget that stops keeps its place without breaking the shell.
Origin: prototype 1, built from a desktop UX talk; see [the discussion](../Concept/prototype-1/Spatial%20Workspace%20Discussion.md) for the prototype, findings and each discovery answer (Q1–Q11).

## Agreed scope

Owner confirmation, 2026-12-08, of the full summary of AC-1 to AC-20 and the exclusions below: "ye confirmed, but don't start yet."

Included:

- The spatial layout is a second shell layout beside the current one (here called Classic). It turns on automatically by the rules in AC-1, both ways, with a remembered override.
- One container window: a work area, two logarithmic side bands and two edge icon strips. On one display the work area is the centre half; when the window spans monitors, it is a whole monitor.
- One window per widget view, live and usable in every zone, with Windows-style minimise, maximise and close buttons, border resizing, drag, shake, edge icons and minimise to the dock.
- One menu bar showing the focused window's commands, and a dock with one icon per widget.
- Monitor detection without a prompt by default, exact detection when the window-management permission is already granted, and a hint when the window covers only one of several monitors.
- The arrangement is remembered per browser.

Rules and constants:

- Ultrawide: screen width at least 2.3 × height. F11 full screen: the page area fills the whole screen within a few pixels.
- Spanning (estimate): the window is clearly wider than its current screen; monitors are assumed equal-sized and side by side.
- Side-band scale: `thumbnail ^ t`, where `t` runs from 0 at the work-area edge to 1 at the icon strip, and `thumbnail` = 96 px ÷ window width (limited to 0.05–1). This gives the same proportional shrink for each equal step outwards.
- Window size: minimum 360×240, maximum the work area between the menu bar and the dock. ~~A new view uses its widget's default size (Calendar 920×640).~~ A new view opens at the shell's default of 920×640: widget manifests declare no size, so every view uses it (noted during implementation, 2026-12-08).
- The shell stacks side windows at scale 0.42 when it places them itself (first arrangement, shake, re-tidying).

Excluded from this version:

- Compact controls on edge icons (for example, a play button). This needs a widget contract field.
- ~~The **Span all monitors** button, pending the owner's test of whether Chrome allows a window across all monitors.~~ The **Span all monitors** button: tested by the owner on 2026-12-08 in the prototype on the triple-monitor setup. Chrome was asked for 7680×1392 at -2560,0 and kept the window at 2560×1392, one monitor, so a browser cannot open a spanning window; stretching by hand (or the later Electron wrapper) is the route.
- Per-window command bars and the focused-window toolbar (prototype variants B and C).
- The prototype's fake windows, frame counter, variant switcher and `?screens=` simulation parameter.
- A keyboard launcher and a pinned/running dock separator.
- De-duplicating shell commands against buttons on widget pages.
- One window per widget instead of one per view.
- Moving windows into side bands or edge icons by keyboard. The dock list and maximise give keyboard routes back to the centre.
- The Electron wrapper.

The prototype code (`src/Platform/Shell/src/prototype-spatial`, `src/Platform/Shell/public/prototype-spatial`, the opt-in in `main.tsx` and the PROTOTYPE launch entry) is removed once this feature replaces it.

## Acceptance criteria

- AC-1 Activation: with the layout setting on **Auto**, the spatial layout is shown when the browser window spans two or more monitors, or when the screen is at least 2.3 times as wide as it is tall and the page fills the whole screen (F11); otherwise Classic is shown. This is re-evaluated live in both directions; for example, leaving F11 on an ultrawide returns to Classic.
- AC-2 Override: **Layout: Auto | Classic | Spatial**, remembered per browser. **Classic** and **Spatial** apply whatever the screen. The setting is in the spatial menu bar and in Classic's header beside **Developer tools**, so Spatial can be chosen from Classic (placement decided during implementation, 2026-12-08).
- AC-3 Switching to Classic: the focused window's view becomes Classic's open view; the spatial arrangement is kept for the next time the spatial layout is shown.
- AC-4 Monitor detection: without permission, monitors are estimated as equal-sized from the window and screen widths. When the window-management permission is already granted, exact monitors are used without a prompt. ~~**Detect monitors exactly** requests the permission; if it is refused or unsupported, the shell says so and keeps estimating.~~ Superseded 2026-12-10 by [Display setups](display-setups.md) AC-2 and AC-3: the permission is requested on the next click once the window covers several monitors.
- ~~AC-5 Hint: when several monitors exist but the window covers one, Classic shows a hint to stretch the window across them.~~ Removed 2026-12-10 by [Display setups](display-setups.md) AC-2.
- AC-6 Zones: on one display, the work area is the centre half. When spanning, it is the middle monitor; for an even count, ~~the primary monitor (exact detection) or the left-of-centre monitor (estimate)~~ the monitor the window is mostly on (superseded 2026-12-10 by [Display setups](display-setups.md) AC-4 and AC-5, which also define coverage and rows). Other monitors are side bands, with edge icon strips at the outer edges. Bezels are drawn, and a side with no monitor is skipped.
- ~~AC-7 First arrangement: the first time the spatial layout is shown, the first widget view is centred in the work area and every other view is stacked in the side bands. Views of a newly installed widget appear stacked in a side band.~~ Superseded 2026-12-10 by [Display setups](display-setups.md) AC-9 to AC-11: views start closed unless they have a saved place in the current setup.
- AC-8 Dragging: windows are dragged by their title bar. In a side band, scale follows the logarithmic curve, from 1 at the work-area edge to about 96 px wide at the icon strip; for example, a 920 px window is about 523, 297 and 169 px wide at 25, 50 and 75% across the band. A dropped window keeps its scale, a drop is nudged back inside its zone (never across the work-area edge or a bezel), and side windows stay live and usable.
- AC-9 Edge icons: a window dropped in an outer strip becomes an icon there, its page still loaded. Clicking the icon restores the window to its previous work-area place. Dragging it out starts the window at thumbnail scale and grows it as it moves inwards; it never shows at full size first.
- AC-10 Shake: rapidly shaking a window while dragging sends the other work-area windows to their nearer side band, tidied into columns. Minimised windows are unaffected.
- AC-11 Resizing: work-area windows resize from all edges and corners with resize cursors, between 360×240 and the work area. Edges stop at the work-area edge. Sizes are remembered. Side windows are not resized directly; a larger window still shrinks to the ~96 px thumbnail at the strip.
- AC-12 Maximise: the maximise button, or a double-click on a work-area window's title bar, fills the work area between the menu bar and the dock; doing it again restores. Double-clicking a side window's title bar brings it to the centre. Dragging a maximised window restores its previous size under the pointer. Maximised state is remembered and refits a changed work area.
- AC-13 Minimise: minimise, maximise and close buttons sit on the right of every title bar. Minimise hides the window into its widget's dock icon, its page still loaded. When all of a widget's windows are minimised, a dock click restores the most recently minimised one to its previous place and size.
- AC-14 Menu bar: spans the work area and shows the focused window's title and commands. Commands follow the shell's existing enablement and outcome messages. Developer-only commands appear only while developer tools are open. The menu bar also holds the layout setting and **Developer tools** ~~and **Detect monitors exactly**~~ (removed 2026-12-10, [Display setups](display-setups.md) AC-2).
- AC-15 Dock: one icon per widget, with a view count and a running dot. A click focuses the widget's most recent visible window, or opens its first view if none is open. Right-click or press-and-hold lists the widget's views with their state (centre, side, edge icon, minimised, closed); picking one brings it to the centre or restores it. A closed view returns to its saved place (2026-12-10, [Display setups](display-setups.md) AC-11). Icons shrink to fit; the dock never scrolls.
- AC-16 Memory: the arrangement (positions, sizes, scales, icons, minimised and maximised states, closed views) survives reloads in the same browser, ~~as one arrangement~~ per display setup ([Display setups](display-setups.md) AC-1). When the zones change, windows keep their state and ~~are re-tidied into the new zones~~ are refitted by [Display setups](display-setups.md) AC-12.
- AC-17 Failures: a window whose widget becomes unavailable shows **Unavailable** in place and recovers when the widget is ready again. A removed widget's windows disappear; their saved places are kept for its return (2026-12-10, [Display setups](display-setups.md) AC-10).
- AC-18 Developer tools: docked and popped-out developer tools, and the `?` markers on windows and commands, work in the spatial layout.
- AC-19 No regression: when the spatial layout is not shown, Classic behaves as before and its existing tests pass.
- AC-20 Manual acceptance: the owner confirms the behaviour on the super-ultrawide in F11, the ultrawide in F11, and the triple monitors with a stretched window.

## Test boundaries

Agreed 2026-12-08:

- Unit tests in `tests/Platform/Shell.Unit` (Node's built-in test runner) on a pure layout module: activation rules, monitor estimation and exact monitors, zones, the logarithmic curve, drop settling, shake, resize limits, maximise/restore, minimise/restore and re-tidying.
- Browser tests in `tests/Platform/Shell` (Playwright against the Vite dev server), with the runtime API and widget pages faked as in the existing tests, and screen information faked for ultrawide, F11 and multi-monitor cases. They cover pointer drags, resizing, the dock, menu-bar commands reaching a widget page, Unavailable and removal, and persistence across reloads.
- No new real-runtime test; the existing integrated tests cover real frames and commands.
- AC-20 is verified manually by the owner and recorded here.

## Verification

Run on 2026-12-08 in `src/Platform/Shell`:

- `npm run test:unit`: 81 tests pass, including 51 spatial unit tests in `tests/Platform/Shell.Unit/spatial*.test.ts`.
- `npx playwright test`: 38 pass and 1 is skipped. The skipped test is the existing real-runtime test (`integrated.spec.ts`), which runs only with `SHELL_INTEGRATED` set and was not run for this feature.
- `npm run build` (type check and production build) passes.

Criteria and their tests (browser tests in `tests/Platform/Shell/spatial.spec.ts`, unit tests in `tests/Platform/Shell.Unit`):

| Criterion | Browser tests | Unit tests |
| --- | --- | --- |
| AC-1 Activation | three AC-1 tests: 16:9, ultrawide F11 and leaving F11, three stretched monitors | `spatialScreens` |
| AC-2 Override | two AC-2 tests | — |
| AC-3 Switching to Classic | AC-3 | — |
| AC-4 Monitor detection | three AC-4 tests: already granted, detect, refused | `spatialScreens` |
| AC-5 Hint | two AC-5 tests | `spatialScreens` |
| AC-6 Zones | two AC-6 tests | `spatialZones` |
| AC-7 First arrangement | AC-7 | `spatialArrangement` |
| AC-8 Dragging | two AC-8 tests: log curve and live side window, nudged drop | `spatialZones`, `spatialDrag` |
| AC-9 Edge icons | AC-9, including the regression for the full-size flash when dragging out | `spatialDrag` |
| AC-10 Shake | AC-10 | `spatialZones`, `spatialArrangement` |
| AC-11 Resizing | AC-11 | `spatialWindowing` |
| AC-12 Maximise | AC-12 | `spatialWindowing` |
| AC-13 Minimise | AC-13 | `spatialDock` |
| AC-14 Menu bar | AC-14 | — |
| AC-15 Dock | two AC-15 tests | `spatialDock` |
| AC-16 Memory | AC-16 | `spatialArrangement`, `spatialDrag` |
| AC-17 Failures | AC-17 | `spatialArrangement` |
| AC-18 Developer tools | AC-18 | — |
| AC-19 No regression | the existing shell browser tests | — |
| AC-20 Manual acceptance | pending: the owner checks the super-ultrawide in F11, the ultrawide in F11 and the triple monitors with a stretched window | — |

Defects found and fixed during implementation, each with a test:

- The restore point followed the window while it was dragged across the work area, so an edge icon restored to the work-area edge instead of where the drag started (unit regression test in `spatialDrag`, browser test AC-9).
- A loaded page in the window under the pointer swallowed the pointer moves, so a maximised window could not be dragged after a reload. Frames now ignore the pointer from the moment a title bar, icon or resize handle is pressed (browser test AC-12).

The prototype code, its opt-in in `main.tsx` and the PROTOTYPE launch entry were removed on 2026-12-08; the prototype remains in git history at commit 6bb8870.

## Usage guide

[Spatial Workspace Usage](../vault/Spatial%20Workspace%20Usage.md).
