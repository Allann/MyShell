---
status: in-progress
status_date: 2026-12-08
---
# Spatial Workspace Usage

The spatial workspace is a second shell layout for ultrawide and multi-monitor setups.
It shows every widget view as a live window: a work area for focused work, side bands where windows shrink but stay usable, and edge icons.
Its behaviour is specified in the [feature specification](../features/spatial-workspace.md).
Automated tests pass for AC-1 to AC-19; the owner's manual check on the three monitor setups (AC-20) is still to be done.

## When it appears

- With **Layout: Auto** (the default), the shell shows the spatial workspace when the browser window is stretched across two or more monitors, or on an ultrawide screen (at least 2.3 times as wide as tall) in F11 full screen.
- Otherwise it shows the familiar layout, called Classic.
- The choice follows the window live, in both directions: leaving F11 on an ultrawide returns to Classic.
- **Layout: Classic** or **Layout: Spatial** forces one layout on any screen and is remembered in this browser.
  The setting is in Classic's header and in the spatial menu bar.
- When the computer has several monitors but the window covers one, Classic shows a hint to stretch the window across them.
- Chrome cannot open a window spanning all monitors by itself; stretch the window by hand.

## Monitors

- Without permission, the shell assumes monitors are the same size as the current one, side by side.
- If Chrome already allows window management for the shell, exact monitors are used without asking.
- **Detect monitors exactly** in the menu bar asks for that permission.
  If it is refused or not supported, the shell says so and keeps estimating.
- On one display the work area is the centre half of the screen.
  When the window spans monitors, the work area is the middle monitor; with an even number, the primary monitor (exact detection) or the one left of centre (estimate).
- The other monitors are side bands, with an icon strip at each outer edge, and bezels are drawn between monitors.
  A side with no monitor has no band.

## Windows

- The first time, the first widget view is centred in the work area and the others are stacked in the side bands.
  Views of a newly installed widget arrive in a side band.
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

- The arrangement (places, sizes, scales, icons, minimised, maximised and closed windows) is remembered in this browser across reloads.
  When the zones change, for example after resizing the window, windows keep their state and are re-tidied.
- Switching to Classic opens the focused window's view there; the arrangement is kept for the next time.
- A window whose widget becomes unavailable shows **Unavailable** in place and recovers when the widget is ready; a removed widget's windows disappear.
- **Developer tools** in the menu bar opens the docked tools on the right of the work area, with Pop out and Dock as in Classic, and `?` markers on window titles and menu-bar commands.

## Tests

- Unit tests: `npm run test:unit` in `src/Platform/Shell` (the `spatial*.test.ts` files in `tests/Platform/Shell.Unit`).
- Browser tests: `npx playwright test spatial.spec.ts` in `src/Platform/Shell`, with screen information faked for 16:9, ultrawide F11, three stretched monitors and exact dual monitors.

[[Usage Index]] · [[Shell]] · [[Shell Usage]]
