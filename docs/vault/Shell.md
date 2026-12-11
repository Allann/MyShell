---
status: in-progress
status_date: 2026-12-05
---
# Shell

- Hosts access to widgets within the ecosystem.
- Continues working when widgets stop or become unavailable.
- Disables functionality that depends on unavailable widgets.
- Finds and installs published widget updates automatically.
- Widgets declare shell contributions using a VS Code-inspired model.
- Embeds web UIs served by widgets; widget execution remains separate.
- Current preference: browser-first shell; see [[Browser Shell]].
- Initial scope excludes extra device integration; hosting and approved installation belong to the runtime agent.
- Agreed 2026-12-05: web shell first in a browser, then an Electron wrapper; see [[Browser Shell]].
- ~~Concept 2026-12-07, not agreed: an optional spatial layout for ultrawide monitors, beside the current layout; see [prototype 1 discussion](../Concept/prototype-1/Spatial%20Workspace%20Discussion.md). A throwaway prototype runs at `?prototype=spatial`; it is not a delivered feature.~~
- Agreed 2026-12-08: a spatial workspace layout that turns on automatically on spanned monitors or an ultrawide in F11, with an Auto/Classic/Spatial override; see the [feature specification](../features/spatial-workspace.md). ~~Implementation in progress; the throwaway prototype at `?prototype=spatial` remains until the feature replaces it.~~ Implemented 2026-12-08 and the prototype removed; automated tests pass, and the owner's manual check on the three monitor setups is pending. See [[Spatial Workspace Usage]].
- Agreed and developed 2026-12-10: [display setups](../features/display-setups.md). Monitors are covered in two dimensions and grouped into rows, and the work area goes on the monitor the window covers most. Places are saved per display setup with no user interaction; views start closed until opened. Spatial uses Classic's theme. The owner's manual check is pending.
- ~~Open: contribution contracts and Electron configuration.~~ The first-slice contribution contract is implemented in [[Shell Contributions]]; broader contracts and Electron configuration remain open.

## First-slice scope

Agreed exclusions, 2026-12-05: Electron; installed-version updates/replacement; multiple runtimes or remote shells; widget-to-widget sharing; events/broker (agreed 2026-12-09 as the [event-delivery feature](../features/event-delivery.md)); production identity/certificate provisioning; startup at logon; Aspire orchestration and direct-process development mode. These remain later work, not delivered behavior. See [[Development Workflow]] for Aspire details.

## First-slice developer tools

Agreed 2026-12-05; implemented increments, with final verification in progress. See [[Shell Usage]] and its linked feature specification:

- A developer-tools sidebar shows widget id, title, version, origin, lifecycle state, container/image names, release path, raw manifest and contributions.
- A timestamped interaction log covers release detection, hash validation, image import, startup, readiness, command invocation/results, removal and errors, including cleanup progress.
- Makes widget lifecycle and interactions observable in support of [[Project Goal]].
- Agreed 2026-12-05: available in every build through a shell toggle; remember open/closed state for the browser session.
- Agreed 2026-12-05: Pop out replaces the sidebar with a separate browser window that can be moved to another monitor, freeing main-shell space. Dock returns it to the sidebar; only one dev-tools view is active, showing the same live details and interaction log. Implemented; final verification is tracked in [[Shell Usage]].
- Agreed 2026-12-05: closing the pop-out hides dev tools; reopening through the shell toggle shows the docked sidebar.
- Agreed 2026-12-05: after shell refresh, previously open dev tools return as the docked sidebar; preserve the browser-session open/closed preference without automatically reopening a pop-out window.
- Agreed 2026-12-05: while dev tools are open (docked or popped out), the shell shows small, keyboard-focusable `?` markers on widget sidebar entries, commands and view-frame boundaries. Hover/focus reveals widget id, contribution id/kind, origin, version and state; the surrounding overlay permits clicks through and controls remain usable.
- Inspection stops at cross-origin frame boundaries; inspecting elements within widget pages requires separate widget support and is deferred.

[[Ecosystem Map]] · [[Widgets]] · [[Shell Contributions]] · [[Widget Distribution]]
