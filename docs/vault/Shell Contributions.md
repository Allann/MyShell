---
status: in-progress
status_date: 2026-12-06
---
# Shell Contributions

- Use VS Code's extension model as conceptual guidance.
- Widgets declare commands, menus, sidebar entries, status contributions, and settings.
- The shell owns placement and a consistent surrounding experience.
- Rich presentations are widget-served web pages embedded by the shell.
- Agreed 2026-12-05, first shell slice: each widget serves a manifest from a fixed path on its own origin declaring identity (id, title, version), views (sidebar entry + embedded page) and commands (id, title; disabled while unavailable).
- Deferred: menus, status items, settings, keybindings, commands with arguments/results.
- Agreed 2026-12-06: a view command may be declared `developerOnly`. The shell shows
  it only while developer tools are open and cannot dispatch it otherwise; it uses
  the same bridge as other commands. First use: Calendars' sample-data loader
  ([[Calendar Widget]]). Contract detail in [[Widget Contract]].
- ~~Open: command execution route, dynamic updates, manifest versioning.~~ First-slice command routing is agreed in [[Events and Commands]]; live registry updates are agreed in [[Widget Availability]]. Manifest versioning remains open.
- Agreed 2026-12-05: a command may target a widget's open view rather than its backend (first case: calculator Clear), delivered by a narrow shell→frame bridge. ~~Declaration format and bridge rules are open.~~ Bridge rules are agreed in [[Security and Isolation]]; command handling follows the MVVM clarification below.
- VS Code is a reference model, not a selected shell implementation.
- Agreed direction 2026-12-05: when-clause enablement over context keys, evaluated in one place by the shell; manifests gain a host-compatibility field (like `engines`/`minAppVersion`) and versioned dependency ranges, added under explicit contract versioning. Syntax needs feature agreement. See [[Prior Art]].
- Developed 2026-12-05, no behaviour change: enablement is decided in one place, the pure `enablement` function in `src/Platform/Shell/src/workspace.ts`. A view is enabled when its widget is ready; a command also needs its frame loaded and no command in flight. The same module projects the runtime snapshot into navigation entries and the open view. This is the seam where when-clauses and activation will attach once they are agreed.
- Clarified 2026-12-05: model presentation responsibilities using [[Widget Presentations]] (MVVM) before choosing command declaration/transport details. ~~The proposed `view`/`backend` target discriminator and `contractVersion` were not agreed; reconsider the contract after the view-model/service seam is clear.~~ Owner clarified that presentation commands route from view to view model; it calls services as needed. Remove the view/backend target-format question from discovery. Shared-contract versioning and wire representation are implementation design details, not an alternative command model.

## First calculator scenario

Agreed 2026-12-05; implemented increments, with final verification in progress. See [[Shell Usage]] and its linked feature specification:

- Support addition, subtraction, multiplication, division, decimal input and Clear; division by zero shows an error.
- Agreed 2026-12-05: familiar keypad input, one operation at a time (for example, `2 + 3 = 5`); no typed expressions, precedence or parentheses.
- The widget UI calls its own backend over HTTP to evaluate calculations, enabling headless verification in support of [[Project Goal]].
- Contribute one command, "Clear calculator"; no persisted state.
- ~~Agreed 2026-12-05, single-user first slice: keep the current calculation in backend memory. Keypad Clear and the shell's Clear calculator command reset the same state, reflected in the widget display. Backend restart loses that state; nothing is persisted to disk.~~ Superseded by revised AC-10: stateless backend evaluation, page-held keypad/display state, and Clear through the view-command bridge. See [[Backend Engineering Standards]] and [[First Shell Hardening]]. ~~The current implementation still needs this refactor.~~ Done and verified end to end 2026-12-05.

Sources: [contribution points](https://code.visualstudio.com/api/references/contribution-points),
[webviews](https://code.visualstudio.com/api/extension-guides/webview).

[[Ecosystem Map]] · [[Shell]] · [[Widget Presentations]]
