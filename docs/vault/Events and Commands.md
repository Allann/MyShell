---
status: in-progress
status_date: 2026-12-09
---
# Events and Commands

- Events are facts about completed changes, such as “location added”.
- Keep events for stopped consumers until they return and process them.
- Commands request an action, such as “create a calendar”.
- Commands require the target widget to be running and ready.
- If the target is unavailable, disable the action or fail the command.
- Do not queue commands on the user's behalf for later execution.
- ~~Agreed 2026-12-05, first shell scenario: shell commands go through the authenticated runtime to the widget command endpoint.~~ Refined during hardening: presentation commands route from view to view model; the view model invokes services when domain work is required. The shell's Clear contribution reaches that same view-model action through the agreed bridge. Direct backend capability calls retain their authenticated runtime route where applicable. See [[Widget Presentations]] and [[Security and Isolation]].
- Rejection before dispatch because a target is unavailable is distinct from a timeout after dispatch, which reports outcome unknown and must not cause an automatic retry.
- Event delivery retries are distinct from deferred command execution.
- ~~Open: acknowledgement, recovery, storage limits, and catch-up mechanics that preserve this guarantee.~~ Agreed 2026-12-09 ([event-delivery agreement](../features/event-delivery.md)): widgets declare `events` in their manifest (contract version 2); the runtime creates each widget's NATS user, stream and durable consumers at install and removes them at uninstall; at-least-once delivery with an idempotent SQLite inbox; new consumers bootstrap once per source from a runtime-relayed snapshot. Production recovery tuning and storage limits remain open.
  In progress 2026-12-09: the shared library `src/Platform/Widget.Events` is built and tested against a real NATS server. It covers the outbox relay, the consumer with its idempotent inbox, the bootstrap position, per-widget permissions and the `events` health state. Calendar runs the relay. The runtime now starts the broker on its own network (published on loopback only, for the runtime itself) and provisions each widget's user, stream and consumers from its manifest at install, removing them at uninstall. Organisation now consumes Calendar's calendar events and bootstraps once from Calendar's snapshot, which the runtime relays from the route Calendar declares. Organisation publishes its own facts through the shared outbox (see [Organisation Usage](Organisation%20Usage.md)). Developed 2026-12-09: end-to-end tests with real Calendar and Organisation containers pass (AC-1, AC-2, AC-6), payloads are documented in AsyncAPI (`docs/events`), and [Events Usage](Events%20Usage.md) describes the scenario. A manual check in the shell is pending.
- Agreed: drop a consumer's backlog when it is uninstalled; events needed by other consumers remain unaffected.
- Stopped consumers retain their backlog until they return or are uninstalled.
- Deferred: short-term archiving; revisit if needed.
- Agreed direction 2026-12-05: CloudEvents as the event envelope; AsyncAPI documents event contracts. Intents (see [[Widget Cooperation]]) let a command name an action rather than a widget; activation may start a target, which is not queuing. See [[Prior Art]].
- ~~Candidate: backlog deletion on uninstall.~~ Resolved: this is the agreed rule.

Verified proof: JetStream interest retention, explicit acknowledgements and a
SQLite inbox/outbox handle stopped consumers, broker replacement and duplicate
delivery. Consumer deletion removes only its interest; full storage rejects new
publication without discarding retained backlog or pending outbox facts.
Production recovery tuning/capacity remain open. See [[Validation Spike Usage]].

[[Architecture Direction]] · [[Widget Connections]] · [[Widget Availability]]
