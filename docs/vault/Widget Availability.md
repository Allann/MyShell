---
status: in-progress
status_date: 2026-12-05
---
# Widget Availability

- Proposed runtime capability: discover widget interfaces and report readiness.
- Distinguish installed, deliberately stopped, starting, ready, and unreachable.
- Separate capability compatibility from process/container health.
- Agreed 2026-12-05, first shell scenario: if an installed calculator stops responding, retain its shell entries but disable them, and show Unavailable in an open view. Restore usability when readiness returns without requiring reinstallation; the rest of the shell stays usable. Implemented first-slice behavior; see [[Shell Usage]] for verification.
- Notify callers and shell contributions when availability changes.
- Agreed 2026-12-05, first shell scenario: runtime-to-shell registry/availability updates use server-sent events, with five-second polling as a fallback if the stream disconnects. This is agreed intent, not production implementation; release-folder polling is separately described in [[Widget Distribution]].
- Manage local execution only where authorized; remote lifecycle control needs explicit authority.
- Discovery reports can be stale; callers still need deadlines and failure handling.
- Use declared dependency relationships to disable only affected functionality.
- Durable delivery and runtime availability are different responsibilities.
- Agreed: retain events for stopped consumers until they return and process them.
- Agreed: commands need a running, ready target; disable or fail, never queue on the user's behalf.
- ~~Automatic widget startup remains undecided.~~ Agreed 2026-12-05 for the first shell scenario: installing a valid release automatically starts the widget. The shell shows Starting on detection and enables its view and commands only once actual readiness is confirmed. Implemented first-slice behavior; final verification and limits are tracked in [[Shell Usage]].
- Agreed direction 2026-12-05: activation events. A widget starts when its view, command or intent is first needed. Add a stopped-but-startable state distinct from unavailable; starting on demand is not command queuing. First-slice start-on-install remains until this feature is agreed. See [[Prior Art]].
- Agreed 2026-12-05: the runtime's closed lifecycle models exactly today's seven states: `starting`, `importing`, `ready`, `unavailable`, `failed`, `removing` and `removed`. A deliberately stopped container stays `unavailable`. `Stopped` arrives with the activation feature, after that feature is agreed. Developed the same day in `src/Runtime/Runtime.Domain` (`WidgetLifecycle`): each state carries only its valid data, and the snapshot schema states the guaranteed fields per state. See [[Widget Contract]].
- Open: runtime failure behavior and event catch-up mechanics.
- Agreed: uninstall drops that consumer's backlog; stopped consumers keep theirs. See [[Events and Commands]].

Local proof: polling reflects real widget health; start/stop changes only that
widget's view and commands. Unavailable commands fail without queuing. This is a
minimal ready/unavailable model, not the full state registry above.
See [[Browser Runtime Spike Usage]].

[[Architecture Direction]] · [[Events and Commands]] · [[Widget Execution]] · [[Widget Connections]] · [[Shell]]
