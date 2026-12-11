# Prompt: display setups, monitor rules and Auto activation for the spatial workspace

Status: ~~prompt for a future session; nothing is agreed yet.~~ Discovery record. All
questions were answered and the owner confirmed on 2026-12-10. The agreed feature is
[display-setups.md](../features/display-setups.md), which was implemented the same day.
Written 2026-12-10 and revised the same day with the owner's ideas (event triggers, new
views start closed, saved display setups). It reopens parts of [spatial-workspace.md](../features/spatial-workspace.md)
(AC-1, AC-4, AC-5, AC-6, AC-7, AC-16), so every change needs the owner's agreement first.

---

You are reviewing three connected things in the spatial workspace:

1. how the shell decides which monitors the browser window covers;
2. when **Auto** switches layout, and what triggers the check;
3. where widget windows go, now as saved per **display setup** instead of one arrangement
   per browser.

Today's rules assume monitors sit side by side at the same height, and they keep a single
arrangement. The owner's setups break both assumptions. Follow `AGENTS.md` and
`.agents/skills/feature-delivery/SKILL.md`; they override anything below.

## 1. Read first

- `docs/vault/Project Goal.md`. Explain how each proposed rule change advances it.
- `docs/features/spatial-workspace.md`: AC-1 Activation, AC-4 Monitor detection, AC-5 Hint,
  AC-6 Zones, AC-7 First arrangement, AC-15 Dock, AC-16 Memory, and the struck-through
  **Span all monitors** finding (Chrome will not open a window across monitors).
- `docs/vault/Spatial Workspace Usage.md`, `docs/vault/Shell.md`,
  `docs/vault/Backend Engineering Standards.md` (where durable user state may live).
- Code: `src/Platform/Shell/src/spatial/screens.ts` (pure rules), `browserScreens.ts`
  (browser facts and refresh), `zones.ts`, `arrangement.ts`, `SpatialWorkspace.tsx`
  (`localStorage` arrangement and zone signature), and the `App.tsx` wiring.
- Tests: `tests/Platform/Shell.Unit/spatialScreens.test.ts`, `spatialZones.test.ts`,
  `spatialArrangement.test.ts`, `tests/Platform/Shell/spatial.spec.ts`.

If the vault contradicts this prompt, the vault wins: ask one focused question.

## 2. The owner's setups

The owner moves between home, work and hot-desk setups, and wants MyShell to behave like
Windows does: Windows recognises each monitor configuration and restores its arrangement.

Home setup, measured 2026-12-10. These are Windows desktop coordinates in physical pixels,
from `System.Windows.Forms.Screen`:

| Monitor | Primary | Bounds (x, y, w × h) | Position |
|---|---|---|---|
| Laptop (`DISPLAY1`) | yes | 0, 0, 2560 × 1600 | below |
| Left external (`DISPLAY5`) | no | −335, −1620, 2880 × 1620 | top left |
| Right external (`DISPLAY6`) | no | 2546, −1620, 2880 × 1620 | top right |

The owner wants the workspace on the two externals only, side by side, without the laptop.
Chrome reports screens in scaled (DIP) coordinates, so capture the real
`getScreenDetails()` output with the probe in section 6 before designing anything.

## 3. What goes wrong today (analysis, to confirm with tests)

1. **Coverage is horizontal only.** `Monitor` has no `top`, and `ScreenInfo` has no
   `viewportTop`. A monitor counts as covered if its x-range overlaps the page by more than
   200 px. The laptop sits under the left external's x-range, so it counts as covered even
   when the window spans only the externals.
2. **This gives three overlapping segments.** The AC-6 odd-count rule then picks the middle
   one, the laptop, as the work area. That work area straddles the real bezel between the
   externals, and the bezels are drawn in the wrong places.
3. **The even-count rule assumes the primary is covered.** Here the primary is the laptop,
   which is never part of the workspace.
4. **The estimate assumes equal monitors in a row.** Without permission it cannot see
   vertical arrangements or mixed sizes.
5. **There is no stability guard.** A window dragged across a boundary briefly overlaps two
   monitors, so Auto can flip to Spatial and back during the drag.
6. **Polling drives detection.** The position is re-read every second, as well as on
   events. Section 4 proposes events only.
7. **One arrangement per browser.** When the zones change, windows are re-tidied
   (AC-16), so going between home and work scrambles both arrangements.
8. **New views are pushed onto the screen.** AC-7 stacks a newly installed widget's views
   in a side band. When a container starts, every view appears on a side monitor even
   though the owner never opened it there.
9. **The hint assumes "stretch across all".** On the home setup that advice is wrong.

## 4. Owner's proposal: trigger on window events, not position

Proposal: re-evaluate when the window is resized, maximised, minimised or restored, and stop
polling the position.

Assessment, to confirm with the probe:

- Stretching across monitors, maximising, restoring and Windows Snap all fire `resize`. These
  are the moments when coverage really changes, so `resize` is the right main trigger.
- In Chrome, minimising usually fires `visibilitychange`, not `resize`. Treat
  `visibilitychange` as "re-check on return", not as a layout change.
- Moving a window **without** resizing fires nothing, except when it lands on a monitor
  with different scaling (`resize`, `devicePixelRatio` change). With permission, Chrome
  also fires `currentscreenchange` on `ScreenDetails` when the window's main monitor
  changes.
- Monitors being added, removed or rearranged fire `screenschange` (with permission).
  These are also the events that mean "the display setup changed" (section 5).
- An unresized window covers one monitor, so moving it should never switch to Spatial.
  Ignoring plain moves therefore also removes the mid-drag flip in 3.5.

Recommended trigger set: `resize`, `fullscreenchange`, `visibilitychange` (on return),
`currentscreenchange`, `screenschange` and `devicePixelRatio` changes. Remove the 1 s poll.
Act only after the facts have been unchanged for about 500 ms.

## 5. Owner's proposal: saved display setups, like Windows

Proposal: recognise each monitor configuration as a **display setup**, as Windows Display
Settings does. Save the MyShell host window's location for that setup, and save every widget
window's place within it. When the owner comes back to a setup, MyShell uses that setup's
saved places.

This makes sense, and it resolves several problems in section 3 together:

- **Setup identity.** Use a fingerprint of the exact monitors: label, size, scale and
  relative position, ignoring order and small offsets. This needs window-management
  permission, because without it the browser exposes only the current screen and
  `isExtended`. Exact detection therefore becomes the normal path for multi-monitor use.
  Without permission, use one "unrecognised" setup with today's estimates.
- ~~**Workspace monitors per setup.** The setup records which monitors form the workspace
  (home: the two externals) and which one holds the work area. Auto-detection becomes only
  the first suggestion for a new setup.~~ Superseded by the owner's decision below: the
  workspace is whatever the shell window covers, worked out silently.
- ~~**Host location.** MyShell can **remember** the expected host location, tell the owner
  where to stretch the window, and recognise when the window is there.~~ Superseded by the
  owner's decision below: MyShell does not manage or remember its host window. (A web
  page cannot move or stretch its own window anyway: owner's test, 2026-12-08.)

### Owner's decision, 2026-12-10: no setup interaction; the shell manages only its own area

- The user places and sizes the shell window however they like. Many users have window
  managers that already do this. MyShell does not save, suggest or restore the host
  window's location.
- MyShell is concerned only with its own work area and side bands inside the window.
- **There is never any user interaction for display setups.** No prompts, confirmations,
  monitor pickers or setup-management screens. Everything just works.
- The workspace is the monitors the shell window covers (rules in questions 5, 9 and 10),
  worked out silently each time the facts change.
- Saving is automatic when needed, usually on window and view events (move, resize,
  maximise, minimise, close, open). There is no explicit save.

### Owner's decisions, 2026-12-10: first use, ultrawide, hint, Detect, theme

- **First use is Classic on one monitor.** Spatial comes into the picture only when the
  browser window is stretched across several monitors.
- **Ultrawide keeps today's rules.** A single ultrawide monitor (2 or 3 monitors' width)
  uses Spatial under the existing AC-1 rules, stretched or in F11. This is unchanged.
- **The stretch hint is removed** (AC-5), and so is **Detect monitors exactly** (AC-4 and
  the AC-14 menu bar). How the monitor permission is handled without it is question 14.
- **Spatial keeps Classic's theme.** Today Spatial uses its own dark navy palette,
  hard-coded in `spatial/spatial.css`. Classic uses a light, green-accented palette in
  `style.css`. The two share no theme tokens, so the look changes when the layout
  switches. The owner does not want that. Spatial's chrome (menu bar, dock, title bars,
  bands, bezels, edge strips) should use Classic's theme. If themes become switchable
  later, Spatial follows whichever theme Classic uses. Likely approach: shared CSS custom
  properties (theme tokens) defined once, and both layouts styled from them.
- **Window places relative to monitors.** Store each widget window by setup, workspace
  monitor and position relative to that monitor, not by page pixels. Saved places then
  survive small changes such as a different browser frame height.
- **New views start closed.** Views of a newly installed or newly started widget stay
  closed, available from the dock (AC-15). A view is shown automatically only if it was
  open and has a saved place in the current setup. This replaces the second sentence of
  AC-7. See the owner's clarification below.

### Owner's clarification, 2026-12-10: widget windows when a container starts

Today's behaviour, as the owner sees it:
1. A new Podman container is placed in the approved folder.
2. The shell recognises it and shows its status in the menu. This happens in Classic, not
   Spatial.
3. When the container has fully started, **every** view it contains opens, all in a side
   band and all at the shell's stacking scale (0.42, inherited from the prototype).

The owner's intent (stated, not yet agreed as acceptance criteria):
- A view that has **never been opened in the current display setup** does not open when
  its container starts. It stays available from the dock.
- A view that **has been opened before in this setup** reappears where it was last used,
  at the same size and scale. Example: a window last left at 1/4 scale at the far left of
  the left side band reappears there, at 1/4 scale.
- Being opened in a different setup does not count; the rule is per setup.

Consequences for the design:
- Save each view's last place per setup: zone (work area, which side band, edge strip,
  dock), position relative to its monitor, size, scale, and maximised or minimised state.
  A side-band position already implies the scale through the logarithmic curve, so
  saving both lets a stored place be checked for consistency.
- Restoring must not re-tidy (AC-16 today re-tidies when the zones change) and must not
  pass through the stacking scale first. The restore must not flash at full or 0.42
  scale, as with the AC-9 regression.
- If the saved place no longer fits (setup re-scaled, monitor slightly different), nudge
  it to the nearest valid spot in the same zone rather than re-stacking.
- The status in Classic's menu is unchanged; this rule concerns only which windows open
  and where.
- **Where setups live.** For now, per browser (`localStorage`), as today's arrangement
  is. Syncing setups across devices waits for the separate persistence decision in the
  Backend Engineering Standards.

## 6. Probe to run first (manual, no code change)

Open MyShell in Chrome, open DevTools, paste this into the console and allow the
window-management prompt. Try each case:
- the window on the laptop only;
- on the left external only;
- stretched across both externals;
- stretched across an external and the laptop;
- maximised, minimised and restored;
- dragged between monitors without resizing.

If possible, also run it at work or at a hot desk. Save the logs in the feature note as
evidence for the triggers and the setup fingerprint.

```js
const d = await window.getScreenDetails();
const dump = why => console.log(why, JSON.stringify({
  window: { x: screenX, y: screenY, ow: outerWidth, oh: outerHeight, iw: innerWidth, ih: innerHeight, dpr: devicePixelRatio, hidden: document.hidden },
  current: d.currentScreen.label,
  screens: d.screens.map(s => ({ label: s.label, primary: s.isPrimary, internal: s.isInternal, left: s.left, top: s.top, w: s.width, h: s.height,
    availLeft: s.availLeft, availTop: s.availTop, availW: s.availWidth, availH: s.availHeight, dpr: s.devicePixelRatio })),
}));
dump('start');
d.addEventListener('currentscreenchange', () => dump('currentscreenchange'));
d.addEventListener('screenschange', () => dump('screenschange'));
addEventListener('resize', () => dump('resize'));
document.addEventListener('visibilitychange', () => dump('visibilitychange'));
document.addEventListener('fullscreenchange', () => dump('fullscreenchange'));
let last = `${screenX},${screenY}`;
setInterval(() => { const now = `${screenX},${screenY}`; if (now !== last) { last = now; dump('moved (poll only)'); } }, 250);
```

The `moved (poll only)` lines show which moves no event reports.

## 7. Questions to settle with the owner, one at a time

Each question has a recommended answer. Ask them in this order, foundation first.

1. ~~**New views on start.** Does "leave them stopped" mean the window stays closed while
   the widget's container still runs, or that MyShell should also leave the container/page
   unstarted until a view is opened?~~ Answered by the owner on 2026-12-10: the concern is
   the windows, not the container (see the clarification in section 5). The owner also
   confirmed on 2026-12-10: **a closed view's page is not loaded** until it is opened from
   the dock. Minimised windows and edge icons keep their pages loaded, as today.
   ~~**A view closed last time.** If the owner closed a view (rather than minimising it or
   leaving it open) the last time it was used in this setup, should it stay closed when
   the container starts again?~~ Answered by the owner on 2026-12-10: **closed views stay
   closed.** Only views that were open or minimised when last used are restored; a closed
   view keeps its saved place for when the owner reopens it from the dock.
2. ~~**Display setup as the unit of memory.**~~ Answered by the owner on 2026-12-10:
   **yes, save per display setup.** Arrangements are stored per setup, keyed by an
   exact-monitor fingerprint that uses Chrome's window-management permission. Without
   permission there is one "unrecognised" setup with today's estimates. Today's single
   arrangement migrates into the first recognised setup.
3. ~~**Fingerprint tolerance.**~~ Answered by the owner on 2026-12-10: setups match on
   the set of monitor models (labels) and sizes plus their relative arrangement. Small
   offsets and listing order are ignored. A changed scale counts as the same setup, with
   places re-fitted. **Identical hot desks (same models, same arrangement) share one
   layout.**
4. ~~**First visit to a new setup.** *Recommended:* suggest a workspace from the covered
   monitors that form one horizontal row, let the owner confirm or pick monitors, then
   save.~~ Answered by the owner on 2026-12-10: **no interaction.** A new setup is
   recognised and saved silently. The workspace is whatever the shell window covers, and
   no widget windows open until the owner opens them.
5. ~~**What counts as covered.**~~ Answered by the owner on 2026-12-10: a monitor is
   covered only when the window overlaps **at least a quarter of its width and a quarter
   of its height**. This replaces the 200 px horizontal-only rule.
6. ~~**Work area in the workspace.**~~ Answered by the owner on 2026-12-10: worked out,
   never chosen. **Odd count: the middle covered monitor. Even count: the covered monitor
   the window is mostly on**, with left of centre breaking an exact tie. The primary
   monitor no longer plays a part.
7. ~~**Triggers.**~~ Answered by the owner on 2026-12-10: **events only, no polling,
   with a half-second settle.** The event set is in section 4. Accepted gap: without
   permission, moving a stretched window without resizing it is noticed only at the next
   event.
8. ~~**Host location.** *Recommended:* save it per setup and show a short instruction when
   the window is not there.~~ Answered by the owner on 2026-12-10: MyShell does not
   manage the host window; the user or their window manager does.
9. ~~**Unequal monitor heights in one row.**~~ Answered by the owner on 2026-12-10:
   **each zone uses only the visible part of its own monitor.** The work area, menu bar and
   dock sit fully on the work-area monitor. Each side band is limited to its monitor's
   visible part. Nothing is placed in parts of the browser window that lie off every
   monitor, and saved places that would land there are nudged into view. This applies with
   exact monitors; the estimate assumes equal monitors.
10. ~~**Vertical stacks.** *Recommended:* not a workspace for now; Auto stays Classic and
    explains why.~~ Answered by the owner on 2026-12-10: **the workspace is the single row
    of covered monitors that contains the monitor the window is mostly on.** Covered
    monitors above or below that row are ignored and nothing is placed on them. A
    one-monitor row gives Classic (unless today's ultrawide rule applies). There is no
    explanatory message.
11. ~~**Managing setups.** *Recommended:* a small list in the layout menu with rename,
    forget and "re-pick monitors".~~ Answered by the owner on 2026-12-10: no
    setup-management screens.
12. ~~**The remaining messages and the permission prompt.** *Recommended:* drop the hint;
    keep **Detect monitors exactly** as a one-time optional step.~~ Answered by the owner
    on 2026-12-10: **remove the hint (AC-5) and remove Detect monitors exactly** (AC-4,
    AC-14 menu bar). A new user starts in Classic on one monitor. Spatial comes into the
    picture only when the browser window is stretched across several monitors, or on an
    ultrawide with today's rules (see section 5).
14. **Monitor permission without a Detect command.** Answered by the owner on
    2026-12-10: **use the next click inside the shell, after the window first covers
    several monitors, to trigger Chrome's one-time prompt.** MyShell shows nothing of its
    own. If the user blocks it, MyShell silently uses the estimate. The owner asked (2026-12-10) whether a window resize, maximise or
    minimise could serve as the user action. It can't: Chrome grants user activation only
    for input delivered to the page (click, key press, tap). Window-frame actions reach the
    page only as `resize` or `visibilitychange`, without activation.
    *Revised recommendation:* when the window first covers several monitors and the
    permission is still undecided, call `getScreenDetails()` on the next ordinary click
    inside the shell. Chrome then shows its own one-time prompt, and MyShell shows nothing
    of its own. Granted: exact monitors from then on. Blocked: the silent estimate. To
    verify with the probe: whether Chrome needs activation for this permission at all,
    by calling `setTimeout(() => getScreenDetails().then(console.log, console.error), 5000)`
    and not clicking.
    *Earlier recommendation, kept for the record:* Telling setups apart and handling the home layout exactly need
    Chrome's window-management permission. Chrome asks for it only after a user gesture,
    and MyShell will no longer ask. *Recommended:* MyShell never prompts. It uses exact
    monitors only if the permission is already granted, for example in Chrome's site
    settings. Otherwise it uses the estimate silently. The setup fingerprint is then built
    from what the browser exposes without permission (current screen size, scale,
    `isExtended`). Accepted limits without permission: two setups whose current screens
    are the same size can't be told apart, and unequal monitors in a row are estimated as
    equal. The home layout still works, because the two externals are equal and the
    estimate only looks across, so the laptop below is ignored.
13. ~~**Windows on a monitor the shell no longer covers.** *Recommended:* keep their saved
    places hidden until the monitor is covered again.~~ Answered by the owner on
    2026-12-10: **no, reset.** A monitor may die and never come back, leaving views with
    no way to be reset. Saved places on a monitor the shell no longer covers are not kept.
    What "reset" does, answered by the owner on 2026-12-10: **the windows move into the
    nearest remaining side band, with the scaling adhered to**, and that becomes their saved
    place. Each window goes to the band position where the logarithmic curve gives its
    current scale, so position and scale stay consistent (AC-8). It is then nudged only
    along the band's height to avoid overlaps. Edge-strip icons move to the outer strip on
    the same side. If the uncovered monitor held the work area, answered by the owner on
    2026-12-10: **work-area windows follow the work area** to its new monitor (question 6),
    keeping their size and relative position and nudged to fit. The windows that were in
    that monitor's side band move to the nearest remaining band by the same scale rule.
    Note: a monitor that is disconnected changes the set of monitors, so it is a different
    setup by question 3, and that new setup starts fresh. The old setup's saved places
    remain only for when the same monitors return.

## 8. Likely shape of the work, once agreed

- `screens.ts`: 2D monitors (`top`, available area), the setup fingerprint and matching,
  row selection, and the work-area choice. Keep these pure functions.
- `browserScreens.ts`: the event-driven refresh without polling, the settle delay,
  `currentScreen`, and the fingerprint inputs.
- A display-setup store: setups, each with its arrangement stored relative to monitors,
  saved automatically on window and view events. It holds no host location and no chosen
  workspace. Migrate today's single arrangement into the first recognised setup.
- `arrangement.ts`: new views start closed; a view is restored only from a saved place in
  the current setup.
- `zones.ts`: bezels and bands from the setup's workspace monitors only.
- Theme: extract Classic's colours into shared theme tokens and restyle `spatial.css`
  from them. Remove the hard-coded navy palette.
- Remove the AC-5 hint from Classic and **Detect monitors exactly** from the spatial menu
  bar, along with their tests, in line with the agreed rule changes.
- No setup UI for users. Developer tools only: the detected monitors, setup fingerprint,
  covered set and chosen work area, as read-only diagnostics.

## 9. Acceptance criteria to propose (draft, for the grilling)

- Home setup, window stretched across both externals: Spatial, two segments, the work area
  on the external the window is mostly on, one bezel at the real boundary, the laptop
  ignored.
- Home setup, window on the laptop only: Classic, with no hint.
- Two covered monitors: the work area is on the one the window overlaps most. On an exact
  tie it is the left one. Three covered monitors: the middle one.
- Home setup, window over both externals and part of the laptop, mostly on the externals:
  Spatial on the two externals, with nothing on the laptop. Window mostly over the laptop
  and one external: Classic.
- Narrowing the shell window so it no longer covers a monitor moves that monitor's windows
  into the nearest remaining side band, at the position matching their scale on the curve,
  and saves them there. Covering the monitor again does not bring back the old places.
- If the uncovered monitor held the work area, its windows move to the new work area,
  keeping their size and relative position, nudged to fit. The new work-area monitor's
  former side-band windows move to the nearest remaining band by the scale rule.
- Monitors of unequal height in a row, with exact monitors: every zone, window, menu bar
  and dock lies within the visible part of its own monitor. A saved place that would fall
  off-screen is nudged into view.
- A monitor overlapped by less than a quarter of its width or a quarter of its height is
  not covered. A window spilling a little onto a neighbouring monitor does not switch to
  Spatial.
- A first-time user with the window on one ordinary monitor sees Classic.
- Ultrawide in F11 or stretched: Spatial, exactly as in today's AC-1.
- No **Detect monitors exactly** command exists. With the permission undecided, the first
  click inside the shell after the window covers several monitors triggers Chrome's
  one-time prompt. Granted: exact monitors are used from then on. Blocked: the estimate is
  used silently and the prompt is never triggered again. With the window on one monitor,
  no click ever triggers it.
- Switching between Classic and Spatial keeps the same theme: same colours, fonts and
  button styles in the menu bar, dock and window chrome as in Classic.
- A window dragged between monitors without resizing never switches layout.
- Stretching or maximising the window across two monitors in a row switches to Spatial
  within about 500 ms of settling, with no polling.
- No prompt, confirmation or setup screen is shown at any point. A new setup is recognised
  and saved silently, and window places are saved on window and view events.
- Leaving home for another setup and coming back restores home's window places unchanged.
  The other setup keeps its own places.
- A new container placed in the approved folder and fully started opens no windows in a
  setup where its views have never been opened; its views appear in the dock.
- A view last used at 1/4 scale at the far left of the left side band in this setup
  reappears there, at the same size and scale, when its container starts again. It never
  shows at the stacking scale or full size first.
- A view opened only in another setup stays closed in this one.
- A view the owner closed when last used in this setup stays closed when its container
  starts again. Reopened from the dock, it returns to its saved place, size and scale.
- A closed view, whether never opened or closed by the owner, has no page loaded. Its page
  loads only when the view is opened from the dock.
- The existing triple-row and ultrawide F11 cases still pass unchanged.

## 10. Tests and documentation

- Unit tests with the probe's real numbers for each setup, plus vertical-stack,
  unequal-height, offset-row and fingerprint-tolerance fixtures. Each test must fail first.
- Playwright cases with faked `getScreenDetails`, `screenschange` and
  `currentscreenchange`. They cover switching setups, the closed-on-start behaviour, and a
  check that no layout change happens without an event.
- Update `docs/features/spatial-workspace.md` (reopened ACs, with superseded text struck
  through) or add a new `docs/features/display-setups.md`, and update
  `docs/vault/Spatial Workspace Usage.md` and the Usage Index, with statuses and dates per
  `docs/vault/Status Guide.md`. Then extend AC-20's manual check to the home setup and at
  least one other setup.
