---
status: in-progress
status_date: 2026-12-10
---
# Spatial Workspace Usage

The spatial workspace is a second shell layout for ultrawide and multi-monitor setups.
It shows every widget view as a live window: a work area for focused work, side bands where windows shrink but stay usable, and edge icons.
Its behaviour is specified in the [feature specification](../features/spatial-workspace.md), with monitor rules and saved places per display setup in [Display setups](../features/display-setups.md) (2026-12-10).
Automated tests pass for both; the owner's manual checks (spatial AC-20, display setups AC-15) are still to be done.

## When it appears

- With **Layout: Auto** (the default), the shell shows the spatial workspace when the browser window is stretched across two or more monitors, or on an ultrawide screen (at least 2.3 times as wide as tall) in F11 full screen.
- Otherwise it shows the familiar layout, called Classic.
- The choice follows the window live, in both directions: leaving F11 on an ultrawide returns to Classic.
- **Layout: Classic** or **Layout: Spatial** forces one layout on any screen and is remembered in this browser.
  The setting is in Classic's header and in the spatial menu bar.
- ~~When the computer has several monitors but the window covers one, Classic shows a hint to stretch the window across them.~~ Removed 2026-12-10: the shell never asks or hints. You (or your window manager) place and size the browser window; the shell manages only the work area and side bands inside it.
- Chrome cannot open a window spanning all monitors by itself; stretch the window by hand.
- The layout is re-checked only when the window is resized, maximised, restored or snapped, enters or leaves full screen, comes back from being minimised, changes display scaling, or (with exact monitors) moves to another monitor or the monitors change. It switches half a second after things settle, so a window dragged across a monitor boundary never flips layout.

## Monitors

- Without permission, the shell assumes monitors are the same size as the current one, side by side.
- If Chrome already allows window management for the shell, exact monitors are used without asking.
- ~~**Detect monitors exactly** in the menu bar asks for that permission. If it is refused or not supported, the shell says so and keeps estimating.~~ Removed 2026-12-10. While the permission is undecided and the window covers several monitors, your next click inside the shell (not inside a widget page) lets Chrome show its own one-time prompt. Allow: exact monitors from then on. Block: the shell keeps estimating and never asks again. With the window on one monitor, nothing asks.
- With exact monitors, a monitor counts only when the window covers at least a quarter of its width and a quarter of its height. The workspace is the row of covered monitors containing the one the window covers most; monitors above or below are ignored. Example: with a laptop below two externals, a window stretched across the externals uses just the externals.
- On one display the work area is the centre half of the screen.
  When the window spans monitors, the work area is the middle monitor; with an even number, ~~the primary monitor (exact detection) or the one left of centre (estimate)~~ the one the window covers most, or the left one on an exact tie. To move it to the other monitor, stretch the window further that way.
- The work area, menu bar and dock stay on the visible part of the work-area monitor, and side windows on the visible part of their monitor, even when monitors differ in height.
- The other monitors are side bands, with an icon strip at each outer edge, and bezels are drawn between monitors.
  A side with no monitor has no band.

## Windows

- ~~The first time, the first widget view is centred in the work area and the others are stacked in the side bands. Views of a newly installed widget arrive in a side band.~~ Changed 2026-12-10: a view never opened in the current display setup stays closed, with no page loaded, until you open it from the dock; it opens in the centre. A newly installed or restarted widget opens no windows.
- Drag a window by its title bar.
  Across a side band it shrinks smoothly, from full size at the work-area edge to about 96 px wide at the icon strip.
  It keeps the size it has when you let go, and stays live and usable.
- A drop is nudged back inside its zone, so no window straddles the work-area edge or a bezel.
- Drop a window on the outer strip to turn it into an edge icon; its page stays loaded.
  Click the icon to bring the window back to its previous place in the work area, or drag it out: it starts small and grows as it moves inwards.
- Shake a window quickly while dragging to send every other work-area window to the nearer side band, tidied into columns.
  Minimised windows stay where they are.
- Resize work-area windows from any edge or corner, between 360×240 and the size of the work area.
  Every view opens at 920×640, as widgets do not declare a size.
- The buttons on the right of each title bar are minimise, maximise (restore when maximised) and close.
  Double-click a work-area title bar to maximise or restore; double-click a side window's title bar to bring it to the centre.
  Dragging a maximised window returns it to its previous size under the pointer.
- Minimise hides the window into its widget's dock icon with its page still loaded.

## Menu bar and dock

- The menu bar spans the work area and shows the focused window's title and commands.
  Commands behave as in Classic, including the messages for rejected or unknown outcomes.
  Developer-only commands appear only while developer tools are open.
- The dock has one icon per widget, with a view count and a dot while any of its views is open.
  A click focuses the widget's most recent visible window; if all are minimised, it restores the most recently minimised one; if none is open, it opens the first view in the centre.
- Right-click or press and hold a dock icon to list the widget's views with their state; pick one to bring it to the centre or restore it.
- The dock shrinks its icons to fit and never scrolls.

## Memory, failures and developer tools

- The arrangement (places, sizes, scales, icons, minimised, maximised and closed windows) is remembered in this browser across reloads, separately for each display setup (see below).
  ~~When the zones change, for example after resizing the window, windows keep their state and are re-tidied.~~ When the zones change within a setup, see "Display setups".
- Switching to Classic opens the focused window's view there; the arrangement is kept for the next time.
- A window whose widget becomes unavailable shows **Unavailable** in place and recovers when the widget is ready; a removed widget's windows disappear.
- **Developer tools** in the menu bar opens the docked tools on the right of the work area, with Pop out and Dock as in Classic, and `?` markers on window titles and menu-bar commands.

## Display setups

Developed 2026-12-10 ([specification](../features/display-setups.md)); the owner's check on the home setup is pending.

- The shell recognises each monitor arrangement by itself, like Windows does: the monitor models, their physical sizes and how they sit in rows. Small offsets, listing order and display scaling do not matter, so identical hot desks share one layout. Without exact monitors, a setup is the current screen's size and whether there are several screens.
- Every window's place, size, scale and state is saved per setup, automatically as you move, resize, minimise, close or open windows. There is nothing to save or confirm.
- A widget that stops and starts again brings back its windows exactly where they were in this setup; a view you closed stays closed, and opening it from the dock returns it to its saved place, size and scale.
- In a setup seen for the first time, every view starts closed. The arrangement used before display setups existed becomes the first setup's.
- When exact monitors first become available (after allowing Chrome's prompt), the windows in use carry over to the newly recognised setup.
- When the zones change within a setup, for example after stretching or narrowing the window:
  - work-area windows follow the work area, keeping their size and place within it;
  - side windows on a monitor still in the workspace keep their place on it;
  - side windows on a monitor no longer covered (or that became the work area) move into the nearest remaining side band, at the spot matching their scale, and only shift up or down to avoid overlapping;
  - edge icons keep their side, or move to the remaining strip.
  Narrowing and then widening again does not bring back the old places.
- Spatial uses Classic's colours, fonts and button styles, so switching layout does not change the look.

## Tests

- Unit tests: `npm run test:unit` in `src/Platform/Shell` (the `spatial*.test.ts` files in `tests/Platform/Shell.Unit`).
- Browser tests: `npx playwright test spatial.spec.ts` in `src/Platform/Shell`, with screen information faked for 16:9, ultrawide F11, three stretched monitors, exact dual monitors and the owner's home setup (two externals above a laptop). The project config uses Chrome; on a machine with only Edge, run it with a local copy of the config that sets `channel: 'msedge'`.

[[Usage Index]] · [[Shell]] · [[Shell Usage]]
