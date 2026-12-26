---
status: agreed
status_date: 2026-12-05
---
# Widget Presentations

- A widget may have no UI.
- A widget may have multiple presentations, owned by different widgets.
- A presentation's owning widget serves its web UI; the shell embeds it.
- Agreed: each widget's web UI runs on its own origin; see [[Security and Isolation]].
- Local hostname/port separation, HTTPS, and connectivity test scope are recorded in [[Browser Shell]].
- Timesheet may own a calendar view of its time data.
- Timesheet may use an Organisation team structure to accumulate hour totals.
- Backend capabilities remain usable and testable independently of presentation.
- Agreed 2026-12-05: use MVVM separation. UI elements bind to a view model; the view model owns presentation state, commands and view logic. Services own domain knowledge and capabilities, with backend placement where needed.
- Keep domain behavior independent of UI structure so a presentation can change without rewriting its domain functionality. This supports independent widgets and headless verification in [[Project Goal]].
- MVVM here defines responsibilities, not a choice of UI framework. Settle these responsibilities before command transport/declaration details.
- Agreed direction 2026-12-05: widgets use a shared widget SDK for the bridge; the shell supplies theme as injected CSS variables. See [[Third-Party Widgets]] and [[Prior Art]]. The bridge part is developed: [[Widget SDK]].
- Until the shell supplies a theme, the shell and every widget are light, whatever the computer prefers. Corrected 2026-12-26: Calendar turned dark on its own when Windows was in dark mode, and other widgets got dark scrollbars.
- Open: presentation ownership contracts and cross-widget aggregation behavior.

[[Ecosystem Map]] · [[Widgets]] · [[Shell Contributions]] · [[Widget Connections]] · [[Widget Composition]] · [[Widget Cooperation]]
