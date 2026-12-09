---
status: concept
status_date: 2026-12-07
---
# Prototype 1: Spatial workspace for ultrawide monitors

Discussion notes on the talk's first prototype ("spatial memory, a messy, organic window manager") and whether the MyShell browser shell can behave the same way without a native window manager.
Source: [talk transcript](../Desktop-UX-Talk-Transcript.md), section 7, and the screenshots in [the Concept folder](..).
Nothing here is agreed; it is input for grilling before any feature specification.

## What the talk demonstrates

- The central ~50% of an ultrawide screen is the focus area; the left and right sides are periphery, good for peripheral vision but poor for working.
- The menu bar and dock move inwards so they span only the focus area (screenshot 213706).
- Dragging a window towards a side shrinks it as it crosses a threshold; it docks there and can be pulled back (213949, 214517).
- Docked windows stay live and interactive; they are still windows, just small.
- There appear to be two tiers: the near periphery holds medium thumbnails in columns, the far edge holds tiny ones (213949).
- A window may reconfigure itself when docked, like responsive web design: the music player collapses to a play/pause control ("turned a window into a widget").
- Shaking a window sends every other window to the sides, an Exposé alternative that is not modal and scales to many windows.
- The warped grid wallpaper only visualises where the morphing happens; the speaker would not ship it.
- One of the demo's own windows is an article on Chrome's HTML-in-Canvas API, which hints at how the demo itself was rendered.

## Does it fit the project goal?

Yes, strongly.
The [Project Goal](../../vault/Project%20Goal.md) is to start, use and stop *any number* of widgets in one ecosystem.
Today's shell shows exactly one widget view at a time (`App.tsx` holds a single `selected` view; `ViewHost` renders one iframe).
A spatial workspace is the first presentation in which many widgets are visibly in use at once, which is the goal's core claim.

It also exercises existing commitments rather than inventing new ones:

- Losing a widget must not break the shell: a window whose widget stops shows **Unavailable** in place and keeps its position, so spatial memory survives the outage.
- [Widget Presentations](../../vault/Widget%20Presentations.md) already allow a widget several presentations; a "compact" presentation for the periphery is a natural extension.
- The shell already owns placement ([Shell Contributions](../../vault/Shell%20Contributions.md)); window placement is more of the same responsibility.

Important scoping: MyShell would manage *its own widget views*, not the operating system's applications.
That is a smaller problem than the talk's, and it is fully inside what a browser page controls.

## Can a browser page do this?

My assessment: yes, for everything that matters in prototype 1, with a few specific traps.

| Talk behaviour | Browser approach | Confidence |
| --- | --- | --- |
| Focus area and periphery | Shell computes zones from `window.innerWidth`; CSS custom properties for zone boundaries. | High |
| Windows that move and shrink | Each window is a shell-owned frame (title bar + commands + widget iframe), positioned and scaled with CSS `transform`. | High |
| Docked windows stay live | Cross-origin iframes keep running and accept input when transformed; the browser maps pointer coordinates. | High |
| Window becomes a compact control | Either resize the iframe so the widget's own media/container queries reflow, or load a declared compact presentation. A pure `transform: scale()` does *not* trigger the widget's responsive layout. | Medium; needs a contract decision |
| Shake to clear | Pointer events on the shell-owned title bar; detect rapid direction reversals. | High |
| Menu bar and dock inside the focus area | Shell header and launcher constrained to the centre zone. | High |
| Warped grid wallpaper | Optional canvas/SVG background; decoration only. | High, low value |
| Many windows at once | Feasible, but each live widget iframe costs memory and CPU. | Medium; measure |

### Traps to design around

- **Moving an iframe in the DOM reloads it.** Reparenting an iframe (for example from a "centre" container into a "dock" container) restarts the widget page and loses its state.
  Keep every window in one stable container and move it only with transforms, or use Chrome's state-preserving `moveBefore()`.
- **Cross-origin iframes swallow pointer events.** Dragging must start on shell-owned chrome (title bar), and the shell must set `pointer-events: none` on all iframes during a drag, or the pointer is lost as it crosses a widget.
- **Focus tracking.** The shell cannot see clicks inside a cross-origin frame.
  It can detect focus moving into a frame (`window` `blur` plus `document.activeElement`), which is enough to raise the window.
- **No thumbnails of widget content.** The shell cannot screenshot a cross-origin frame, and HTML-in-Canvas is experimental and unlikely to allow cross-origin content.
  Peripheral windows must therefore be live (scaled) frames or widget-supplied compact presentations, not snapshots.
- **Browser chrome eats height.** The Fullscreen API (needs a user gesture) or the planned Electron wrapper removes it; neither changes the shell code.
- **Developer-tools markers** (`?` inspectors) must follow scaled windows or be hidden in the periphery.

## Keep the current UI; add a layout option

I agree with keeping today's sidebar-and-single-view layout as the default and adding a spatial layout as an option.

- Shell setting: **Layout: Classic | Spatial**, remembered per browser like the developer-tools preference.
- When the window is ultrawide (for example `matchMedia('(min-aspect-ratio: 21/9)')`), the shell may *suggest* Spatial once, but never switches automatically.
- Both layouts consume the same `workspace.ts` projection (navigation, enablement, open views).
  Spatial adds a pure layout model (window id → zone, position, scale, z-order) beside it, so it is testable headlessly like `enablement`.
- The sidebar navigation becomes the launcher (the talk's dock) in Spatial mode.
- Spatial on a 16:9 laptop could still work with narrow side zones, but it is not the target; the talk explicitly designs for wide screens only.

One behavioural difference to settle: Classic opens one view and replaces it; Spatial opens a window per view and keeps them all.
That means Spatial changes how many widget frames are live at once, which affects resource use and any widget that assumed it was the only visible view.

## Contract implications (for later discussion)

- **Compact presentation.** Should a widget declare an optional compact view (own path, small fixed size) for the periphery?
  Recommended: yes, optional; without one, the shell shows the normal view scaled down.
  This is how the music-player-to-button effect works without the shell knowing anything about the widget.
- **Size hints.** Preferred, minimum and compact sizes in the manifest would let the shell place windows sensibly.
- **Visibility signal.** The bridge could tell a widget whether it is focused, peripheral or hidden, so it can throttle work.
  Optional and later.
- None of these are needed for a throwaway prototype; scaled live frames are enough to judge the feel.

## Proposed throwaway prototype

Question to answer: *does a browser-hosted spatial workspace feel worth having on an ultrawide, and do the browser traps above bite in practice?*

- ~~Standalone page outside `src/Platform/Shell`, disposable, and explicitly not production code, so it does not go through the feature-delivery flow.~~ Changed while building: Calendar frames only allow the shell origin to embed them (`frame-ancestors`), so the prototype is mounted inside the real shell behind a URL parameter.
  It is still throwaway and outside the feature-delivery flow; see [What was built](#what-was-built).
- ~~Six to ten fake windows: mostly same-origin pages, plus at least one real cross-origin frame (the calculator on `*.dev.localhost`) to test drag, scaling, input and focus across origins.~~ Superseded 2026-12-07 by the owner's suggestion below.
- Real windows from the **Calendars** widget, which declares four views (Calendars, Jurisdictions, Holiday definitions, Calendar holidays), each with its own commands.
  This tests, with real cross-origin frames:
  - drag, scaling, input and focus across origins;
  - several live windows from one widget at once, which Classic never does, so any shared-state or "I am the only view" assumption in the widget shows up;
  - a per-window command bar with real commands, including the developer-only *Load Australian holidays*, which loads sample data so the views have content to judge legibility by;
  - data-dense list/table views, which are a harder legibility test in the periphery than the calculator keypad.
- Optionally add the calculator as a second origin, to check that windows from two different widgets behave the same, and pad with a few fake same-origin windows to reach the six to ten needed for the shake and many-windows tests.
- Behaviours: focus zone, drag-to-dock with shrink threshold, two periphery tiers, pull back to centre, shake to clear, layout persisted in `localStorage`.
- One fake widget with a compact presentation, to compare "scaled" against "reflowed" in the periphery.
- Judge on your actual ultrawide: legibility of scaled frames, whether input in docked windows is usable, frame rate while dragging with ten live frames, memory per live frame.

Exit: either a go/no-go, or a list of agreed behaviours to grill into `docs/features/spatial-workspace.md` before production work, per the [project ground rules](../../../AGENTS.md).

## What was built

Removed 2026-12-08: the spatial workspace feature replaced this prototype, so its code, opt-in and launch entry were deleted; it remains in git history at commit 6bb8870.
The sections below describe the prototype as it was.

Throwaway code, marked `PROTOTYPE` in every file:

- `src/Platform/Shell/src/prototype-spatial/` (layout geometry, window catalogue, component, styles).
- `src/Platform/Shell/public/prototype-spatial/` (fake media player and filler-page styles).
- A three-line opt-in in `src/Platform/Shell/src/main.tsx`: the normal shell is unchanged unless the URL has `?prototype=spatial`.
- A VS Code launch entry, **PROTOTYPE 1: spatial workspace (Calendar scenario)**.

### Run it

Press **F5** with that launch entry selected, on the ultrawide.
It prepares the Calendar scenario as usual and opens `https://shell.dev.localhost:7443/?prototype=spatial&variant=A`.
If the Calendars and calculator releases are not already in `artifacts/calendar-scenario/approved`, copy them in from `releases` (see [Calendar Usage](../../vault/Calendar%20Usage.md)).
Maximise the browser or press F11 to make the window full screen.
**Reset layout** in the menu bar clears the saved layout (`localStorage` key `PROTOTYPE-spatial-layout (wipe me)`).

### What it does

- One dark container fills the browser, as in screenshot 213839: the centre half is the work area, dashed lines mark the side bands, and the darkest outer strips hold icons.
- The menu bar and dock span only the centre half.
  The dock lists every view; a dot marks open ones; clicking brings a view back to the centre.
- Windows: the four real Calendar views, the real calculator, a fake media player and three fake filler windows (notes, reading list, inbox).
- Drag a window by its title bar.
  Crossing into a side band shrinks it to 42%, still live and usable; crossing into the outer strip turns it into an icon.
  The decision follows the pointer, not the window centre.
- Icons keep their frame loaded and running, hidden.
  Click an icon to restore it to where it last was in the centre; drag it to place it elsewhere.
- The media player's icon keeps a play/pause button, which sends the player's command to its hidden, still-running frame: the window-to-widget effect from the talk.
- Shake a window (rapid left-right while dragging) to send every other centre window to its nearer side, tidied into columns.
- Double-click a side window's title to bring it back to the centre.
- The layout is remembered across reloads.
- The menu bar shows live frame count and frames per second; **Developer commands** reveals developer-only commands such as *Load Australian holidays*.

### Variants: where commands live

Switch with ← → or the yellow pill at the bottom (`&variant=A|B|C`):

- **A — Menu bar in the container.** One menu bar shows the commands of the focused window, like the macOS menu bar in screenshot 213839.
  Windows have only a thin title bar.
  This is your stated preference.
- **B — Command bar on every window.** Each window has its own command row under its title bar.
  Included so you can see it, as requested.
- **C — Toolbar on the focused window.** No command bars on windows; a single floating toolbar attaches to whichever window has focus.

### Verified 2026-12-07

Driven in headless Chrome at 3440×1300 against the real runtime, Calendars and calculator containers:

- Nine live frames at the display's full refresh rate (165 fps reported) at rest; drag smoothness on real hardware is still for you to judge.
- Menu-bar dispatch of *Load Australian holidays* reached the focused Calendars frame and was acknowledged.
- A side-band Calendar window stayed interactive (its 24 buttons were reachable inside the scaled frame).
- Dragging to the outer strip produced an icon; its play/pause button started the hidden player.
- Shake moved the other windows to the sides; all three variants rendered; the layout survived reload.
- The existing shell unit tests still pass (30/30); the default shell UI is unaffected without the URL parameter.

Not verified: real pointer feel, legibility on your physical screen, memory per frame (use Chrome's Task Manager), and behaviour across more than one Chrome version.

### Findings so far

- **Calendar duplicates its commands inside its own pages.** Each Calendar view already shows Refresh / New / Generate buttons and tabs to the other three views.
  In variant B those commands appear twice in every window, which supports your instinct against per-window command bars.
  It also asks whether shell-declared view commands are needed at all when the page has the buttons, or whether they matter mainly for keyboard shortcuts, a menu bar and the commands of a window in the periphery.
- **Calendar's in-page tabs overlap the shell's windows.** Opening its four views as four windows gives four copies of the same tab strip.
  A spatial shell may prefer one window per widget with in-page navigation, or views that omit their own tabs when the shell hosts them separately.
  This is a contract question for later.
- **The browser traps were real but manageable.** Iframes had to stay in one container to avoid reloads, frames needed `pointer-events: none` while dragging, and fake windows had to use `srcdoc` because the shell may not frame its own URLs.

## Dock options

Assumed to refer to the dock (the prototype's yellow variant switcher is temporary and will go).
The prototype dock has one button per *view* (nine today, five of them from two widgets) and scrolls sideways once it overflows the centre half, so items disappear off its ends.

How macOS handles the same pressure:

| macOS behaviour | What it would mean here |
| --- | --- |
| One Dock icon per *application*, not per window | One icon per widget; Calendars becomes one icon instead of four. |
| Clicking an icon of a running app brings its windows forward; right-click or long-press lists its windows and actions | Clicking a widget icon focuses its most recent window; a pop-up lists its views (open and closed) and recent windows. |
| A running-app dot; a separator between pinned apps and running-only apps | Dot for widgets with open windows; pinned widgets left of a separator, others appear only while open. |
| The Dock never scrolls: icons shrink, and magnification enlarges them under the pointer | Shrink icons to fit the centre half, with optional magnification; never scroll. |
| Launchpad and Spotlight for everything not in the Dock | A searchable launcher (keyboard shortcut) for all installed widgets and views, so the dock need not hold everything. |
| Minimised windows go to the right end of the Dock | Not needed: the edge icons already play that role. |

~~Recommendation to try next: one icon per widget with a pop-up list of its views, a running dot, shrink-to-fit with no scrolling, and a keyboard launcher for everything else.~~ Agreed 2026-12-07 and built in the prototype (`Dock.tsx`), except the keyboard launcher, which is deferred:

- One icon per widget, with a badge counting its views (Calendars shows 4).
- Click focuses that widget's most recently used window, or opens its first view if none is open.
- Right-click or press-and-hold lists the widget's views and where each one is (centre, left/right side, edge icon, closed); picking one brings it to the centre.
- A dot marks widgets with open windows; icons magnify under the pointer; icons shrink to fit and the dock never scrolls.
- Verified in headless Chrome 2026-12-07: grouping, the pop-up, most-recent focus, press-and-hold, and no scrolling at a 1280 px window.
- Not done: pinned/running separator (meaningless with six widgets).
This also answers open question 6 in part: views stay separate windows, but they are grouped under their widget in the dock.

## Multiple screens

Owner's setups: a super-ultrawide (about three screens wide), an ultrawide (about two screens wide), and three same-size monitors.
Assumed: the first two are single displays.

What a browser can do:

- **Single wide display:** nothing to span.
  A maximised or F11 full-screen browser already covers it; the layout only needs to adapt zone widths to the aspect ratio.
- **Detecting several screens:** yes, in Chrome and Edge.
  The Window Management API (`window.getScreenDetails()`) lists every screen's position, size and scale after a one-time permission prompt, and fires an event when screens change.
  Without permission, `screen.isExtended` only says whether there is more than one.
- **Fitting the layout to monitors:** yes, once the window covers several screens.
  The shell can put the centre zone on the middle monitor, make the side monitors the side bands and the outer edges the icon strips.
  Windows can also snap so they never straddle a bezel.
- **Maximising across all monitors:** not by itself.
  Windows maximises a window onto one monitor, and browser full screen targets one screen.
  Workarounds:
  1. Un-maximise the browser and drag its edges across all three monitors.
     Windows allows this, and the shell then detects which screens it covers.
     Manual, but works today.
  2. Have the shell open a window sized to all screens (`window.open` with position and size, allowed across screens by the same permission).
     Chrome may shrink it to one screen; untested.
  3. One full-screen window per monitor.
     It looks right, but moving a widget window to another monitor would reload its frame, which loses the live-window behaviour.
  4. The planned Electron wrapper can create one frameless window covering every display.
     This is the reliable answer and fits the agreed browser-then-Electron sequencing in [Browser Shell](../../vault/Browser%20Shell.md).

~~Proposed prototype step (not yet agreed): a screen-aware layout.
Zones follow monitor edges when the window spans several screens; a `&screens=` URL parameter simulates layouts such as three 1920×1080 monitors on any display; and an experimental "span all screens" button tests option 2.~~ Agreed 2026-12-07 and built in the prototype (`screens.ts`):

- **One display** (including the super-ultrawide and the ultrawide): unchanged, the centre half is the work area.
- **Several monitors:** the middle monitor, or the primary one for an even count, is the work area, with the menu bar and dock.
  The other monitors are side bands, and the outer edges hold icons.
  Bezels and monitor names are drawn.
  A side that has no monitor is skipped, so with two monitors windows go only to the other one.
- **Drops settle inside their zone,** so no window is left across the work-area edge or a bezel.
- **Changing setup re-tidies:** when the zones change (window resized, moved onto other monitors, or a different setup), windows keep their tier and are moved into the new zones.
- **Detect screens** (menu bar) asks Chrome or Edge for permission once; afterwards detection runs automatically on load and follows window moves about once a second.
- **Span screens (experimental)** appears once more than one screen is detected.
  It opens a window sized to all screens' available area, then reports in a message what size the browser actually allowed.
- **Simulation:** add `&screens=1920x1080,1920x1080,1920x1080` to the URL (mark the primary with `*`, as in `2560x1440*,2560x1440`) to split the window as if it covered those monitors.

To try it on the triple-monitor setup, either un-maximise Chrome and stretch it across all three monitors, then press **Detect screens**, or press **Span screens** after detecting and read the reported size.

Verified 2026-12-07 in headless Chrome with simulated setups only: three 1920×1080 monitors at 5760×1080, two 2560×1440 monitors with the left one primary, and a single 5120×1440 super-ultrawide.
Zones, menu bar and dock placement, bezel settling and side stacking were as described.
The first run found the dock centred on the whole window, across the bezel in the two-monitor case; it is now centred on the work area.
Not verified: real detection and the permission prompt (headless Chrome has no real monitors), whether Chrome lets the spanning window cover all three screens, and mixed-scaling monitors.

Finding: on dedicated side monitors the shrunken windows bunch up next to the work-area monitor and leave most of each side monitor empty.
A larger shrink size when the sides are whole monitors may suit better.

## Related talk prototypes (not yet discussed)

- **Prototype 2, associative memory** (scrapbook attached to a document) overlaps [Data Sharing](../../vault/Data%20Sharing.md) and [Shared Context](../../vault/Shared%20Context.md): items dragged between widgets with provenance.
- **Prototype 3, episodic memory** (privacy-preserving attention history and timeline) overlaps [Runtime Telemetry](../../vault/Runtime%20Telemetry.md): the runtime already records widget interactions, and the shell could record focus/dwell per widget without content.
- Both would sit naturally on top of a spatial workspace, but each needs its own discussion folder (`prototype-2`, `prototype-3`).

## Decisions so far

- 2026-12-07, owner: use the Calendars widget rather than the calculator as the real widget in the prototype, because it has more root views.
- 2026-12-07, owner: windows in the side bands stay live and interactive.
- 2026-12-07, owner: a window pushed all the way to the edge becomes an icon, and may keep a compact control (like a media player's play button).
- ~~2026-12-07, owner preference, to be judged in the prototype: one large container with child windows and no duplicated command bars (variant A); variants B and C are there to compare against.~~
- 2026-12-07, owner, after trying the prototype: likes "just about everything" about variant A (one container, one menu bar showing the focused window's commands, thin title bars).
  B and C are not preferred.
- 2026-12-07, owner: one dock icon per widget, as recommended in [Dock options](#dock-options).
- 2026-12-07, owner: make the prototype screen-aware, as proposed in [Multiple screens](#multiple-screens).
- 2026-12-07, owner concern, to iterate on: the dock at the bottom.
  It is one button per view and scrolls sideways when it overflows, like a carousel.
  Look at how macOS solved this before redesigning; see [Dock options](#dock-options).

## Open questions

1. ~~Is the target your own ultrawide only, or must Spatial also behave sensibly on 16:9 and multi-monitor setups?~~ Answered: the owner uses a super-ultrawide, an ultrawide and three monitors; see [Multiple screens](#multiple-screens). 16:9 single screens remain open.
2. ~~Should peripheral windows be live and interactive (talk behaviour) or display-only until pulled back (cheaper, simpler)?~~ Resolved: live and interactive.
3. Is a widget-declared compact presentation or compact command (as the prototype's player uses) acceptable as a contract addition, or should the shell only scale?
4. Should window layout persist per browser (simple) or per user via the runtime (portable across machines)?
5. ~~After trying it: which command placement (A, B or C)?~~ Resolved: A.
   Still open: should shell-declared view commands exist when the widget page has the same buttons?
6. Should a widget with several views open as one window with in-page navigation, or one window per view?
7. ~~Which dock design?~~ Resolved: one icon per widget (built).
8. ~~Should zones follow monitor edges on multi-monitor setups?~~ Agreed and built.
   Still open: is manual spanning acceptable until Electron, and should side windows be larger on dedicated side monitors?
9. Does Spatial ship in the browser shell first, or wait for the Electron wrapper so it can run frameless and full-screen?

## Feature discussion (2026-12-08)

The owner asked to turn the prototype into a real shell feature; discovery is in progress and nothing is agreed as a specification yet.
Requested: the spatial layout turns on when the browser spans more than one monitor, or on an ultrawide in F11 full screen; side windows shrink gradually (logarithmically) from full size to edge-thumbnail size with distance; fix the edge icon that appears full size before shrinking when dragged out.

Answers so far:

- Q1, 2026-12-08: switch automatically both ways, with a remembered **Layout: Auto | Classic | Spatial** override (default Auto).
  Leaving spatial opens the focused window as the single view in the current layout; the spatial arrangement is remembered for next time.
- Q2, 2026-12-08: detect spanning without a prompt by default: a window clearly wider than its monitor spans several, assumed equal-sized and side by side.
  When window-management permission is already granted, use the exact monitors from the Window Management API, and offer a **Detect monitors exactly** action.
  The trigger is the window covering two or more monitors; a window on one of several monitors does not trigger.
  (The owner's "1 of 3 screens" label came from exact detection: Chrome records that shell.dev.localhost was allowed window management on 2026-12-07.)
- Q3, 2026-12-08: when several monitors are found but the window covers one, stay in the current layout and show a hint to stretch the window across them, with a **Span all monitors** button.
  Spatial turns on only when the window spans monitors.
  Whether the button ships depends on testing whether Chrome lets that window cover all monitors (not yet tried).
- Q4, 2026-12-08: side windows shrink logarithmically (the same proportional shrink per equal step outwards) from full size at the work-area edge to thumbnail size (about 96 px wide, an edge icon) at the icon strip.
  The scale follows the pointer continuously while dragging and is kept where the window is dropped.
  Tried in the prototype first, at the owner's request.
- Prototype update, 2026-12-08: logarithmic shrink built; measured widths for the 920 px Calendars window across a side band were 920, 523, 297, 169 and 97 px at 0, 25, 50, 75 and 100%.
  The edge-icon bug is fixed: a window dragged out of an icon starts at thumbnail scale (11.5%) and grows as it is dragged in, instead of flashing full size.
  Cause: the hidden window behind an icon was kept at full scale and animated down.
- Found 2026-12-08, outside this feature: the runtime stopped with an unhandled "Invalid URI" error from its health probe when Podman came back during start-up reconciliation while widget containers were still starting.
  [Shell Usage](../../vault/Shell%20Usage.md) says the runtime keeps running and retries.
  ~~Not yet reported as a bug fix task.~~ Fixed 2026-12-08: `podman port` printed nothing for a container that was not serving yet, so the address became `http://`; the Podman adapter now reports that as an ordinary Podman failure, which the health check treats as unhealthy.
  See the [first shell scenario verification](../../features/first-shell-scenario.md).
- Q5, 2026-12-08: after trying it, the owner confirmed the logarithmic shrink feels right; keep it.
- Q6, 2026-12-08: an ultrawide is a screen whose width is at least 2.3 times its height (21:9 or wider); F11 full screen means the page area fills the whole screen within a few pixels.
  A maximised (non-full-screen) ultrawide window stays in the current layout unless the override selects Spatial.
- Q7, 2026-12-08: first-version scope agreed as proposed.
  In: container with work area, logarithmic side bands and edge icons; Auto/Classic/Spatial setting and automatic switching; one window per view, live everywhere; title-bar drag, double-click to centre, close; drops settle inside their zone; edge icons restore on click and start small when dragged out; shake; one menu bar with the focused window's commands (developer-only commands only while developer tools are open); per-widget dock with view count, running dot, most-recent click and view list; prompt-free monitor detection, exact detection when granted, **Detect monitors exactly**, and the stretch hint; arrangement remembered per browser and re-tidied on screen changes; Unavailable in place and removal; developer tools and markers keep working.
  Deferred: compact controls on icons (contract field), Span all monitors (pending the owner's test), B/C variants, fake windows, frame counter, variant switcher, keyboard launcher, pinned separator, command de-duplication, one window per widget, Electron.
  The owner added for the first version: resizing by window borders, maximise, and minimise to the dock icon (details under discussion).
- Q8, 2026-12-08: work-area windows resize from all edges and corners with resize cursors; side windows are not resized directly.
  Minimum 360×240; maximum the work area between menu bar and dock; edges stop at the work-area edge.
  Sizes are remembered with the arrangement; new views use the widget's default size (Calendar 920×640).
  The logarithmic curve scales larger windows proportionally, so they still reach the ~96 px thumbnail.
- Q9, 2026-12-08: a maximise button beside close fills the work area between menu bar and dock, leaving the side bands visible; pressing it again restores.
  Double-click on a side window's title brings it to the centre; on a work-area window it maximises or restores.
  Dragging a maximised window restores its previous size under the pointer, then moves normally.
  Maximised state is remembered and refits a changed work area.
  Maximising across the whole container is not offered.
- Q10, 2026-12-08: Windows-style minimise, maximise and close buttons on the right of every title bar (replacing the prototype's red dot).
  Minimise shrinks the window towards its widget's dock icon and hides it; its page stays loaded.
  Dock click focuses the most recent visible window, or restores the most recently minimised one to its old place and size when all are minimised; the view list shows **Minimised** and restores on pick; the running dot stays.
  Shake and re-tidying leave minimised windows alone; minimised state is remembered.
- Q11, 2026-12-08: test with unit tests on a pure layout module (`tests/Platform/Shell.Unit`) and Playwright browser tests (`tests/Platform/Shell`) with the runtime and widget pages faked and screen information faked for ultrawide, F11 and multi-monitor cases; the prototype's `?screens=` parameter does not ship.
  Final manual acceptance by the owner on their three setups.
  No new real-runtime test.
- Confirmed 2026-12-08: the owner confirmed the full summary ("ye confirmed, but don't start yet").
  Recorded as the agreed [feature specification](../../features/spatial-workspace.md); implementation is on hold until the owner says to start.
- Span test, 2026-12-08: the owner tried **Span screens** on the triple-monitor setup.
  Chrome was asked for 7680×1392 at -2560,0 and kept the window at 2560×1392, one monitor, so a browser cannot open a window across all monitors.
  The **Span all monitors** button is excluded; stretching by hand (or the later Electron wrapper) is the route.
- Implemented 2026-12-08 after the owner said to proceed: see the [feature specification](../../features/spatial-workspace.md) and [usage guide](../../vault/Spatial%20Workspace%20Usage.md).
  Automated tests pass; the owner's manual check on the three setups is pending.
