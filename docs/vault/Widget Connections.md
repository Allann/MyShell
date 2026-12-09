---
status: discussed
status_date: 2026-12-05
---
# Widget Connections

- Agreed: the same interface and behavior for local and remote widgets.
- Candidate: gRPC for shell-to-widget and widget-to-widget calls.
- Agreed: durable event catch-up; commands require an available target and are not queued.
- ~~Proposed topology: direct calls for commands/queries, brokered delivery for events.~~ Agreed 2026-12-09 for events: brokered delivery through the runtime-owned NATS JetStream, with widgets connecting directly and snapshots relayed by the runtime ([event-delivery agreement](../features/event-delivery.md)). Commands and queries are unchanged.
- See [[Events and Commands]] for the agreed distinction.
- Event sourcing is a persistence choice, not a competing transport; see [[Architecture Direction]].
- Location still affects latency, availability, discovery, and authentication.
- Browser pages cannot directly use native HTTP/2 gRPC.
- Candidates for web UI access: gRPC-Web, JSON transcoding, or a controlled bridge.
- Open: transport selection and browser streaming requirements.

Source: [gRPC in browsers](https://learn.microsoft.com/en-us/aspnet/core/grpc/browser).

[[Widget Execution]] · [[Widget Availability]] · [[Widget Presentations]] · [[Security and Isolation]]
