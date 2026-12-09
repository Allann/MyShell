---
status: discussed
status_date: 2026-12-05
---
# Architecture Direction

## Working architectural style

Proposed: a service-oriented widget ecosystem with a declarative web shell,
independently deployed vertical slices, direct request/response, and durable
event-driven integration. Event/command availability behavior is agreed in
[[Events and Commands]]; transport, broker, and runtime design remain proposals.

Agreed container starting shape: backend, built web assets, and data-access code
together, with durable storage separate from the replaceable container. A vertical
slice describes business responsibility; a container describes deployment.

## Separate the concerns

| Concern | Role |
| --- | --- |
| gRPC | Transport for requests, responses, and streams. Candidate, not selected. |
| Event messaging | Delivers facts between widgets; retains them for stopped consumers. |
| Message broker | Routes messages and may retain them for absent consumers. |
| Event sourcing | Stores authoritative widget history as events from which state is reconstructed. |
| Event store | Persists that history; not automatically a broker. |
| Widget runtime | Discovers capabilities, reports readiness, and manages permitted local execution. |

Event sourcing is not an alternative to gRPC. An event-sourced widget can use
gRPC and a broker; a widget using ordinary database state can publish events.
Recommendation: do not require event sourcing ecosystem-wide. Choose it where
history and reconstruction justify schema evolution, replay, and projection costs.
[Event sourcing](https://learn.microsoft.com/en-us/azure/architecture/patterns/event-sourcing).

## Proposed communication model

- Permit direct widget calls through discovered, versioned interfaces for results needed now.
- Agreed: retain events for stopped consumers until they return and process them.
- Agreed: commands require a running, ready target; disable or fail them when unavailable.
- Agreed: nothing is queued on the user's behalf for later command execution.
- A command requests an action; an event records something that already happened.
- Keep widget identities and capabilities stable; resolve endpoints rather than hard-coding addresses.
- Keep business traffic independent of the shell UI process.
- Keep authorization at the receiving interface; discovery is not authorization.
- Give each widget ownership of its domain data. Shared physical infrastructure need not mean shared domain tables.

A broker must support the agreed event catch-up behavior. Storage limits and
recovery must preserve that guarantee rather than silently expire unprocessed
events. Consumers need safe duplicate handling, acknowledgements, and
ordering rules appropriate to their data. New installations also need an initial
state/replay strategy; receiving only future events may be insufficient.
[Messaging reliability](https://www.rabbitmq.com/docs/reliability).

Where saving state and publishing an event must succeed together, consider a
transactional outbox: save state and an outgoing record in one transaction, then
publish with retries. Consumers still handle duplicates. This does not imply
Azure infrastructure or event-sourced persistence.
[Outbox pattern](https://learn.microsoft.com/en-us/azure/architecture/databases/guide/transactional-out-box-cosmos).

## Availability and stopped widgets

Proposed: [[Widget Availability]] supplies capability and readiness information
to the shell and other widgets. It need not proxy every call.

| Situation | Proposed behavior |
| --- | --- |
| Required immediate capability absent | Disable affected functionality or report a bounded failure. |
| Optional capability absent | Continue independent behavior. |
| Event consumer stopped | Agreed: retain events until the consumer returns and processes them. |
| Consumer uninstalled | Agreed: drop that consumer's backlog; preserve events needed by other consumers. |
| Command target unavailable | Agreed: disable or fail; do not queue for later execution. |
| Widget stops during a call | Caller handles failure even if discovery previously reported ready. |
| Broker unavailable | Widget-local work may continue if its outbox can safely retain events; integration pauses. |

Commands are not deferred to a queue. A running container is not proof that the
widget is ready. Timeouts can leave a mutation's outcome uncertain, so retries
of writes need operation identity or reconciliation.
[gRPC deadlines](https://grpc.io/docs/guides/deadlines/).

Retention must explicitly distinguish a stopped consumer from one permanently
removed. Uninstall drops that consumer's backlog; stopped consumers keep theirs.
Storage mechanics remain open and short-term archiving is deferred in
[[Events and Commands]]. Retiring one consumer must not discard events still
needed by others.

## Central database versus broker

A central database can underpin a deliberately designed queue or event service.
Tables alone do not supply subscriptions, acknowledgement, consumer positions,
retention, redelivery, or dead-letter handling. Building those adds platform work.

Recommendation: evaluate a mature durable broker before building a database-backed
broker. RabbitMQ and NATS JetStream are candidates, not selections. Shared broker
infrastructure adds an availability dependency and operating cost. Its history
must not automatically become every widget's authoritative business history.
[RabbitMQ reliability](https://www.rabbitmq.com/docs/reliability),
[JetStream](https://docs.nats.io/concepts/jetstream).

## Alternatives and tradeoffs

| Approach | Strength | Tradeoff |
| --- | --- | --- |
| Direct calls only | Smaller initial platform; clear immediate results. | Temporal coupling; no durable catch-up by itself. |
| ~~Broker for every interaction~~ | ~~Unified messaging and temporal decoupling where asynchronous.~~ | Superseded as an offline command-queue option; commands require an available target. |
| Direct calls + durable events | Fits interactive UI and independently stopped widgets. | Two interaction modes, eventual consistency, and messaging operations. |
| Central mediator for all workflows | Explicit workflow coordination. | Can accumulate domain logic and become a shared bottleneck. |

Recommendation: the hybrid model. Add a workflow coordinator only for a business
process that needs one; it need not become the shell or a universal traffic hub.

## Hosting distinction

~~Browser versus desktop presentation remains open.~~ Agreed 2026-12-05: a web
[[Browser Shell]] first, then an Electron wrapper around the same shell. Host-side runtime responsibilities exist in either model.
The following desktop distinction is conditional, not a desktop-host decision.

The Windows desktop shell/webview host is distinct from its backend. Widget and
platform backends can be containerized; a Linux container is not automatically
the host for a native Windows desktop window. Containerizing shell web assets or
its backend is a separate choice. Do not introduce a desktop/container conflict
by requiring every concern to have the same deployment shape.

~~Open: should accepted background work survive its target widget being stopped?~~
Resolved on 2026-12-05: events survive stopped consumers; commands are not queued.
See [[Events and Commands]]. ~~Runtime, broker placement, and catch-up mechanics remain open.~~ Agreed 2026-12-09 in the [event-delivery agreement](../features/event-delivery.md): the runtime owns one NATS JetStream container on its own network; widgets connect directly with per-widget credentials, publish through an outbox and bootstrap from a runtime-relayed snapshot.

~~Use durable messaging for facts and work that may complete later.~~ Superseded:
durable catch-up applies to events only, not commands on the user's behalf.

[[Container Hosting]] · [[Shell Contributions]] · [[Widget Connections]] · [[Widget Availability]] · [[Widget Cooperation]]
