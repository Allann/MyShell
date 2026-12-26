# Event delivery, slice 1: Calendar → Organisation

Status: Agreed, 2026-12-09. ~~In progress.~~ Developed 2026-12-09: all six increments built and their automated checks pass. Manual check inside the shell in Chrome is pending.
The owner confirmed shared understanding ("yes, confirmed") on 2026-12-09, after ten questions each answered "yes, as recommended" (question 3 with the correction recorded under Decisions).

## Problem and outcome

Widgets that share data must keep working when the widget that owns the data is stopped, and must catch up on what they missed when they return ([Events and Commands](../vault/Events%20and%20Commands.md), [Data Sharing](../vault/Data%20Sharing.md)).
The [validation spike](../vault/Validation%20Spike%20Usage.md) proved NATS JetStream with a SQLite outbox and inbox can do this, but none of it exists in the platform.
Organisation's slice 1 fills its copy of Calendar's calendars from sample data, so AC-1's event-fed replica and AC-9 of the [Organisation agreement](organisation-widget.md) remain unverified.

This slice builds platform event delivery and proves it with the two real widgets that can publish and consume: Calendar publishes calendar facts, and Organisation consumes them.
It advances the [Project Goal](../vault/Project%20Goal.md) by letting independently installed widgets cooperate through published facts instead of direct coupling.

## Agreed scope

### Broker

- The runtime starts and owns one NATS JetStream container: digest-pinned (starting from the spike's `nats:2.12.0-alpine` pin), with a named volume for retained events, on a runtime-owned Podman network that widget containers join.
- Widgets reach it at `nats://broker:4222`, passed in their environment with their credentials.
- ~~No host port is published, except in development and tests.~~ Amended 2026-12-09: the runtime runs on the host and must create streams, consumers and users, so the broker is published on a random **loopback** port only, as widget containers already are. Only the runtime holds the admin password; widgets use their own restricted users over the Podman network.
- It starts with the runtime, is reconnected after a runtime restart, and keeps running when the runtime stops, as widget containers do.

### Widget contract version 2

- The manifest gains an optional `events` section:
  ```json
  "events": {
    "publishes": ["calendar.created", "calendar.changed", "calendar.retired"],
    "consumes": [{ "from": "calendars", "types": ["calendar.*"] }],
    "snapshot": "/api/snapshot"
  }
  ```
- The runtime accepts contract versions 1 and 2. A version 1 release has no events and installs unchanged (Calculator stays on version 1).
- Calendar and Organisation move to version 2.
- Validation checks that type names and patterns are well formed, `from` is a valid widget id, and `snapshot` appears only with `publishes`.
- The runtime knows nothing about widgets in advance: it learns each widget's events from its release at install and forgets them at uninstall.
- Payload schemas are documented in AsyncAPI; the runtime does not validate payloads.

### Install and uninstall

- At install, before the widget first starts, the runtime creates:
  - the widget's own NATS user, which may publish only under `<widget-id>.>` and read only its own consumers;
  - the widget's stream for subjects `<widget-id>.>`;
  - a durable consumer for each `consumes` entry, so events published while the consumer is stopped, or before its first start, are kept for it.
- Ownership comes from the subject: Calendar publishes `calendar.created` on `calendars.calendar.created`. Type names need no widget prefix.
- Consuming from a widget that isn't installed is allowed; events arrive once it is installed.
- Uninstall deletes the widget's user and consumers, dropping its backlog and nothing else.

### Delivery

- Widgets connect to NATS directly; the runtime does not relay events.
- Publishing: an outbox relay sends rows in order as CloudEvents (`id`, `source`, `type`, `time` and the extension attribute `sequence`, the outbox position) and marks a row sent only after JetStream acknowledges it.
- Consuming is at least once: the widget applies an event and records its CloudEvents `id` in an inbox table in the same SQLite transaction, then acknowledges. A redelivered event changes nothing.
- The relay, consumer loop and inbox live in a shared .NET library, `src/Platform/Widget.Events`, which each widget bundles.
- Without a broker configured, or while it is down, a widget works as today: outbox rows stay pending, consumers idle, and `/health` stays healthy while reporting `events: disconnected`.

### Bootstrap

- A consumer asks the runtime for a source's snapshot; the runtime relays the request to the route the source declared, as it relays capability calls.
- The snapshot returns the source's state and its outbox position. The consumer applies it, then skips retained events with a `sequence` at or below that position. Its durable consumer exists from install, so there is no gap.
- Bootstrapping happens once per source. If the source is absent, the consumer reports that it is waiting for that source and retries later; nothing is queued on the user's behalf.

### Calendar changes (amends the [Calendar agreement](calendar-widget.md))

- Publishes `calendar.created`, `calendar.changed` (name or active state) and `calendar.retired`, each carrying the calendar's id, name, `isActive` and version.
- Serves `/api/snapshot`: every calendar, retired ones included, with Calendar's outbox position.
- **Retire** replaces **Delete** for calendars only. It is confirmed, final in this slice, and keeps the calendar's holidays and date queries working. Lists hide retired calendars unless **Show retired** is ticked. Jurisdictions, holiday definitions and calendar holidays stay deletable.
- New records of every kind get UUIDv7 ids; existing ids are kept.
- The Australian sample's calendar publishes `calendar.created` like any other.

### Organisation changes (amends the [Organisation agreement](organisation-widget.md))

- The Calendar replica comes from Calendar's snapshot and events, and drops the calendar code; views and editors show the name.
- An inactive calendar shows "(inactive)" and neither flags locations nor blocks assignment.
- A retired calendar flags its locations "Needs attention" and cannot be newly assigned (AC-4d).
- Calendar's snapshot is authoritative: after bootstrap the replica is exactly the snapshot, except that a calendar a location still uses but missing from it is kept by name and marked retired.
- Stale events are ignored by version, as the replica already does.
- Organisation's own outbox facts are also published to the broker.
- The sample organisation no longer creates calendars: Brisbane gets the replica calendar named **Aussie** if known, otherwise no calendar; Paris gets none. AC-12 is amended accordingly.
- The People replica stays fed by sample data and test fakes.

### Developer tools (added 2026-12-09)

- Each widget's details show the events it publishes and consumes, and whether its broker access is provisioned.
- A new **Events** list shows recent events crossing the broker, live: time, source widget, type, sequence and id. Payloads are never shown, because they may carry HR data the shell otherwise never sees.
- The runtime watches the broker as its admin user.
- ~~Proposed details, not yet confirmed:~~ Confirmed 2026-12-09 ("proceed with the developer tools as proposed"):
  - the runtime keeps the most recent 200 events in memory, observed since it started, and does not persist them;
  - the feed reaches the shell through the existing change stream and snapshot.

### Exclusions

- People and Organisation's AC-11; the People widget does not exist yet.
- Organisation's AC-10 (context broadcast), which belongs to shell context sharing.
- Payload schema validation; AsyncAPI documents only.
- Production recovery tuning and capacity sizing.
- Un-retiring a calendar.
- Authorization of who may edit or retire.

## Acceptance criteria

- AC-1: With Organisation stopped, retiring a calendar in Calendar and then starting Organisation shows "Needs attention" on the locations that use it.
- AC-2: Installing Organisation after Calendar already holds calendars bootstraps its replica from Calendar's snapshot, then applies later events; it agrees with Calendar.
- AC-3: A duplicate delivery changes nothing; a crash after committing but before acknowledging leaves exactly one effect.
- AC-4: With the broker down, both widgets keep working locally; pending events are delivered, in order, once it returns.
- AC-5: A widget's credentials cannot publish under another widget's id or read another widget's consumers.
- AC-6: Uninstalling Organisation removes only its user, consumers and backlog; Calendar keeps publishing and other consumers are unaffected.
- AC-7: Contract version 1 releases, including Calculator, install unchanged; a version 2 manifest with malformed `events` is rejected with a clear problem.
- AC-8: Calendar's calendars can be retired but not deleted; a retired calendar keeps its holidays and date queries, is hidden unless **Show retired** is ticked, and publishes `calendar.retired`.
- AC-9: Creating, renaming and (de)activating a calendar publishes `calendar.created` or `calendar.changed` with id, name, `isActive` and version; Organisation shows the new name and "(inactive)" accordingly.
- AC-10: New Calendar records get UUIDv7 ids; existing ids are unchanged.
- AC-11: The sample organisation creates no calendars; Brisbane gets **Aussie** when the replica knows it.
- AC-12: A calendar a location uses but missing from Calendar's snapshot is kept by name and marked retired.
- AC-13: With no broker configured, each widget runs standalone as before and reports `events: disconnected`.
- AC-14: Developer tools show each widget's declared events and broker provisioning, and a live list of recent events (time, source, type, sequence, id) without payloads.

## Test boundaries

- Domain and HTTP (fakes): Calendar retire, snapshot and published facts; Organisation applying events, bootstrap, the authoritative snapshot and stale-event handling; contract validation.
- `Widget.Events` against a real, pinned NATS container in Podman: relay order, pending rows while the broker is down, duplicates, the commit-before-ack window, and credential refusals.
- Runtime: broker container, network, users, streams and consumers created on install and removed on uninstall; reconnection after a runtime restart.
- End to end with the real runtime and Calendar and Organisation containers: AC-1, AC-2 and AC-6.
- Scripts: `scripts/Prepare-EventsScenario.ps1`, a matching F5 configuration, and a QA script running all of the above.

## Decisions

- 2026-12-09: developer tools show event declarations and a live, payload-free feed of events crossing the broker ("Declarations + live feed (Recommended)").
- 2026-12-09: the runtime reaches the broker through a loopback-only published port with a runtime-held admin password, instead of a helper container; amends "no host port" ("Loopback admin port (Recommended)").
- 2026-12-09: the first event-delivery slice is Calendar → Organisation, not People first ("yes, as recommended").
- 2026-12-09: the runtime owns one NATS JetStream container on its own network ("yes, as recommended").
- 2026-12-09: widgets declare events in their manifest. ~~Widgets register their events with the runtime when they start, so the runtime knows nothing about them.~~ The owner first preferred self-registration ("the runtime can't know anything about widgets, they come and go"), then chose the manifest ("you said it was getting detail from manifest files. I like that better"): the runtime still knows nothing in advance and learns from each release at install.
- 2026-12-09: bootstrap through a runtime-relayed snapshot with a `sequence` position, once per source ("yes, as recommended").
- 2026-12-09: direct NATS connections with per-widget credentials, outbox relay, idempotent inbox and a shared `Widget.Events` library ("yes, as recommended").
- 2026-12-09: Calendar publishes calendar facts, retire replaces delete for calendars, snapshot, UUIDv7 ("yes, as recommended").
- 2026-12-09: payload is id, name, `isActive` and version; Organisation's replica drops the code; inactive and retired stay distinct ("yes, as recommended").
- 2026-12-09: the sample stops creating calendars; Calendar's snapshot is authoritative ("yes, as recommended").
- 2026-12-09: developer tools show declared events, broker provisioning and a live list of recent events without payloads ("Declarations + live feed"); the last 200 in memory, through the change stream and snapshot ("proceed with the developer tools as proposed").
- 2026-12-09: widgets work without a broker; test layers and scripts as in Test boundaries ("yes, as recommended").
- 2026-12-09: contract version 2 adds `events`; the runtime accepts 1 and 2 ("yes, as recommended"). ~~Reject `publishes` types outside the widget's own id prefix.~~ Corrected before confirmation: ownership comes from the subject namespace, because agreed type names (`calendar.*`, `orgUnit.*`) do not carry the widget id.

### Implementation choices within the agreement

These details were chosen while building. They are not separate decisions by the user; reopen them if any conflicts with intent.

- **Configuration:** a widget reads its broker settings from its `Events` configuration section (`Events__Url`, `Events__User`, `Events__Password`), which the runtime will fill at install. No URL means standalone.
- **Envelope:** events travel as CloudEvents 1.0 in structured JSON mode. `source` is the publishing widget's id and `sequence` is its outbox position. The event `id` is also the JetStream message id, so a resend after a crash is stored once.
- **Replies:** each widget receives replies only under its own inbox prefix, `_INBOX_<widget-id>`, so its broker permissions can keep it from reading another widget's replies. The runtime's users must allow exactly that prefix.
- **Consumer names:** a consumer's durable consumer is named after the consuming widget, on the source widget's stream, which is named after the source widget.
- **Failures:**
  - A message that is not a CloudEvent is set aside (terminated) instead of being retried forever, so it cannot hold back later events.
  - An event that fails to apply is redelivered after a delay.
- **Health:** `/health` answers `{"events": "connected"}` or `{"events": "disconnected"}`. The runtime's readiness check still reads only the status code.
- **Known limit:** the inbox keeps every applied event id. Pruning is not part of this slice.
- **Shared naming:** the subject, inbox-prefix, broker-address and environment-variable names live in `Widget.Contracts` (`EventNaming`), so the runtime and `Widget.Events` cannot drift apart.
- **Broker resources:** container `<prefix>-broker`, volume `<prefix>-broker` and network `<prefix>-events`. Widget containers reach the broker by the network alias `broker`.
- **Broker ownership:** the broker container carries its own label, `io.myshell.broker=<prefix>`, not the runtime's container label. Start-up reconciliation removes any runtime-labelled container without an installation, and that would otherwise remove the broker. A container with the broker's name but without the label is never touched.
- **Passwords:** each installation's broker password, and the admin password, are an HMAC of one random secret in the runtime's cache folder (`broker.secret`). They are stable across restarts and need no catalog change; a reinstall gets a new installation id and so a new password.
- **Users** live in the server configuration. The runtime rewrites it and reloads the server (SIGHUP) on each change. A user with nothing to publish is denied publishing altogether, because an empty allow list would allow everything.
- **Consumers:** they read from the start of the source's stream (deliver all); a bootstrap position skips what the snapshot already covers.
- **Plan and timing:**
  - The runtime applies the whole plan after every install, uninstall and start-up. Consumers are deleted when not planned, and streams are never deleted.
  - A consumer of an uninstalled source is created once that source's stream exists.
  - With no widget declaring events, no broker is started.
- **Failures:** a broker that cannot be reached never fails an installation. The failure is logged, the widget still starts with its credentials, and the plan is applied again at each safety rescan until it succeeds.
- **Snapshot relay (increment 5):**
  - A consumer asks for a source's snapshot with a NATS request on `_MYSHELL.snapshot.<source>`. Each consumer may publish only to the snapshot subjects of the sources it consumes.
  - The runtime answers as the admin user: it calls the snapshot route in the source's manifest, as it relays capability calls.
  - The runtime replies with the header `MyShell-Snapshot: waiting` when the source is not installed or not ready, declares no snapshot, or fails to serve it. Nothing answers while the runtime is down.
  - In both cases the consumer asks again after its retry delay, and consumes no events until the snapshot is applied.
  - The runtime starts serving with itself, waits for the broker to run, and connects afresh when the connection is lost, because a restarted broker may publish a new loopback port.
- **Resets (2026-12-26, [Leave slice 2b](leave-widget.md)):** every outbox database has a permanent random id, sent with each event as the CloudEvents extension attribute `origin`.
  - After a reset or reinstall a publisher's positions start over, so a consumer that only compares positions would skip its new events.
  - A consumer that sets `FollowsResets` records the origin its snapshot named. An event from another origin makes it read the snapshot again: if the snapshot is from a new origin it replaces the copy, otherwise the event is a leftover of an earlier installation and is ignored.
  - A copy taken before origins existed is taken once more.
  - Organisation and Leave follow Calendar's resets. People's and Organisation's snapshots name no origin yet, so consumers of those behave as before.
  - Tests: `PublisherResetTests`, against a real broker.
- **Bootstrap once:** a consumer counts as bootstrapped once its inbox records a position for the source, even position 0. It applies the snapshot and records the position in one transaction.
- **Consumer transactions** are immediate (`BEGIN IMMEDIATE`). An applier reads, then writes, and must not fail to upgrade its lock behind another writer.
- **Organisation's outbox:** Organisation's facts move to the shared `event_outbox`.
  - Facts already in its old `outbox` table are moved on first open, keeping their positions, and the old table is dropped. They are published once delivery runs.
  - `/api/facts` and `/api/snapshot` read the shared outbox. A fact's effective date comes from its data.
- **Developer tools (AC-14):**
  - The runtime subscribes as admin to every subject. It skips runtime (`_…`) and JetStream (`$…`) subjects, anything that is not a CloudEvent, and any envelope whose `source` is not the widget that owns the subject.
  - Only the envelope is read.
  - An id already held is not added again, because a resend after a crash reaches core subscribers twice.
  - Broker provisioning is reported runtime-wide (`none`, `provisioned`, `pending`), because the runtime applies one plan for all widgets. The shell shows it beside each widget that declares events.
  - `RuntimeSnapshot` gains the required `broker` and `events` fields, and the generated SDK types follow.
- **Unknown types:** a `calendar.*` type Organisation does not know is recorded as seen and otherwise ignored.
- 2026-12-12: paged snapshots, for [People slice 2](people-widget.md#delivery-slices): the consumer requests pages until it has them all, the runtime relays `?page=n`, a snapshot reports `page`, `size` and `total`, all pages are applied in one transaction and the earliest page's position is recorded; single-page sources are unchanged ("yes, as recommended").

## Verification

Developed (2026-12-09).
- Increment 1, contract version 2 (AC-7, validation part): `tests/Platform/Widget.Contracts.Tests` (108 tests, all passing), including `EventDeclarationTests` (valid publisher and consumer declarations, events needing version 2, malformed type names, patterns and sources, a snapshot needing published types, origin-relative snapshot routes, duplicates, null lists, version 1 manifests keeping their exact JSON shape, round-tripping) and `ReleaseValidationTests` (versions 1 and 2 accepted, 0 and 3 rejected, mismatched release and manifest versions rejected). `SchemaDriftTests` cover the new `WidgetEvents` and `EventSubscription` records and the version and pattern rules. The Widget SDK's generated `contract.ts` is regenerated and builds; shell type-check and 81 unit tests pass; `tests/Runtime/Runtime.Tests` (44) and the acceptance scenario for an unsupported version (now 3) pass.
- Increment 2, Calendar publishing (AC-8, and Calendar's side of AC-9 and AC-10). Tests:
  - `tests/Platform/Widget.Events.Tests`: 5 tests for the shared SQLite outbox (namespace `MyShell.EventDelivery`).
  - `tests/Calendar/Calendars.Domain.Tests`: 113 tests, including `CalendarPublishingTests` for the retire rules and the facts published per change.
  - `tests/Calendar/Calendars.Tests`: 51 tests, including `PublishingTests` for:
    - retire instead of delete;
    - retired calendars hidden from lists;
    - outbox order and versions;
    - the snapshot position;
    - the Australian sample publishing once;
    - the version 2 manifest.
  - Calendar acceptance: the HTTP scenarios pass, including the new "Calendars are retired, never deleted" scenario. The stale-change and dangling-reference scenarios now retire calendars.
  - Calendar UI: 29 node tests cover the retire service call, the retire confirmation and its failures, and **Show retired**.
  - Every suite above passes. Calendar's architecture tests (8) also pass, now allowing `Widget.Events`.
- Blocked on this machine:
  - **Browser scenarios:** the 8 Playwright-backed Calendar scenarios fail before they start, because the `chrome` channel isn't installed. The Retire and **Show retired** rendering has therefore not been checked in a browser.
  - **Release-file symlink:** the Runtime acceptance scenario for a symlink in place of a release file needs Windows symlink privilege. Neither failure is related to this change.
- Increment 3, `Widget.Events` delivery (the Delivery section, AC-3, the library side of AC-4, AC-5 and AC-13). Tests:
  - `tests/Platform/Widget.Events.Tests`: 19 tests, all passing. Each runs against its own pinned `nats:2.12.0-alpine` container in Podman, with a restricted user per widget. They cover:
    - relay order and the CloudEvents envelope;
    - events staying pending while the broker is stopped, then delivered in order once it is back;
    - an unacknowledged event blocking later ones;
    - a resend after a crash being stored once;
    - applying each event once and acknowledging it;
    - duplicate delivery changing nothing;
    - a crash between commit and acknowledgement leaving exactly one effect;
    - failed applies being redelivered;
    - events at or below the bootstrap position being skipped;
    - malformed messages being set aside;
    - publishing under another widget's id being refused;
    - reading another widget's consumer being refused;
    - the hosted service reporting `connected` and then `disconnected`;
    - no broker configured meaning no connection.
  - Calendar now runs the relay. `tests/Calendar/Calendars.Tests` (53) covers `/health` reporting `events: disconnected` with no broker and with an unreachable one, while events stay pending.
  - Calendar's architecture, domain and HTTP acceptance suites pass. Its 8 browser scenarios remain blocked by the missing Chrome.
- Increment 4, runtime broker and provisioning (Install and uninstall, the runtime side of AC-5, AC-6 and AC-7). Tests:
  - `tests/Runtime/Runtime.Domain.Tests` `BrokerPlanTests` (7) cover:
    - users, permissions, streams and consumers derived from manifests;
    - widgets without events needing nothing;
    - consumers of absent sources;
    - deterministic order;
    - the access a widget starts with.
  - `tests/Platform/Widget.Contracts.Tests` `EventNamingTests` (2) cover the shared naming.
  - `tests/Runtime/Runtime.Infrastructure.Tests` `PodmanEventBrokerTests` (8) run against real Podman and the pinned image. They cover:
    - no broker without events;
    - the broker on its own network with the `broker` alias, published only on 127.0.0.1;
    - per-widget users enforced by NATS;
    - streams and consumers;
    - uninstall dropping the consumer's user and consumers while the publisher keeps its stream and events;
    - a consumer created once its source installs;
    - a stopped broker restarted with its retained events;
    - a same-named container that isn't ours left untouched;
    - stable, distinct passwords.
  - `tests/Runtime/Runtime.Tests` `ContainerOrchestrationTests`: a widget declaring events joins the broker network with its own credentials, and one without events starts as before.
  - `tests/Runtime/Runtime.Acceptance` `EventBroker.feature` (5 scenarios) covers:
    - provisioning before the container first starts;
    - widgets without events untouched and the broker never started;
    - uninstall removing only the consumer's user and consumers;
    - a restart re-applying the plan with the same credentials;
    - an unreachable broker not stopping an install, with provisioning retried at the next rescan.
- ~~Not yet proven in real containers: a widget container reaching the broker through the `broker` alias with its credentials.~~ Proven by increment 6 below.
- Increment 5, Organisation as consumer and the runtime-relayed snapshot (Organisation changes, Bootstrap, the parts of AC-1, AC-2, AC-9, AC-11, AC-12 and AC-13 testable without both widgets in containers). Tests, all passing on 2026-12-09:
  - `tests/Organisation/Organisation.Domain.Tests` (102): `CalendarReplicaTests` cover:
    - inactive calendars shown, not flagged and still assignable;
    - renames and reactivation applied, stale versions ignored;
    - retirement recorded, even for an unknown calendar, and final;
    - bootstrap authoritative: used calendars missing from the snapshot kept as retired, unused ones dropped.
  - `SampleOrganisationTests`: the sample creates no calendars; Brisbane gets an unretired **Aussie** when known, otherwise none; Paris gets none.
  - `tests/Organisation/Organisation.Infrastructure.Tests` (9): facts go to the shared outbox with UUIDv7 ids; an older database's facts move across keeping their positions; a change inside a consumer's transaction commits or rolls back with it.
  - `tests/Organisation/Organisation.Tests` (10), `EventTests` cover:
    - calendar events applied once each over HTTP views;
    - bootstrap from a snapshot, then skipping covered events;
    - `/health` reporting `events: disconnected` standalone;
    - the valid version 2 manifest.
  - `tests/Organisation/Organisation.Ui.Tests` (26): "(inactive)" in the location tree and the calendar picker.
  - `tests/Platform/Widget.Events.Tests` (21, real NATS): bootstrapping once, waiting while told to or while nothing answers, applying only later events, and a failed snapshot recording nothing.
  - `tests/Platform/Widget.Contracts.Tests` (111): the snapshot subject and waiting header.
  - `tests/Runtime/Runtime.Domain.Tests` (65): consumers may ask only for their sources' snapshots.
  - `tests/Runtime/Runtime.Infrastructure.Tests` (18, real Podman): the broker serves snapshot requests once running, answers "waiting" and then the snapshot, and refuses a request for a source the widget does not consume.
  - `tests/Runtime/Runtime.Tests` (47): `SnapshotRelayTests`. `FaultTests` (unhealthy) failed once and passed on rerun, a known intermittent failure.
  - `tests/Runtime/Runtime.Acceptance` `EventSnapshots.feature` (3): relaying to the declared route, and waiting while the source is absent or failing. 67 scenarios pass. The symlink scenario still needs Windows privilege.
  - Calendar's domain (113) and HTTP (53) suites still pass.
- Developer tools (AC-14), 2026-12-09. Tests:
  - `tests/Platform/Widget.Contracts.Tests` (113): drift tests cover `ObservedEvent` and the `broker` and `events` fields of `RuntimeSnapshot`.
  - `tests/Runtime/Runtime.Tests` (51) cover:
    - `ObservedEventTests`: the 200 most recent events, oldest first; a resend kept once; the broker state changing only when it differs;
    - `SnapshotRelayTests`: the watch service records what the broker reports.
    - `ReleaseValidationTests.IncompletePublication` failed once and passed on rerun, a known intermittent failure.
  - `tests/Runtime/Runtime.Infrastructure.Tests` (19, real Podman): the watch sees a published envelope but not snapshot requests, non-CloudEvents, or an envelope whose source doesn't own the subject.
  - `tests/Runtime/Runtime.Acceptance` `EventBroker.feature`: the runtime reports the broker as `provisioned`, `none` or `pending`, then `provisioned` after a retry. 67 scenarios pass; the symlink scenario still needs Windows privilege.
  - Shell: `tests/Platform/Shell.Unit/eventTools.test.ts` (3) covers declarations, broker wording, and newest-first events without payload fields. The type-check and all 84 unit tests pass.
  - **Blocked:** the Playwright spec "developer tools show declared events, broker provisioning and recent events without payloads" is written but cannot launch, because the `chrome` channel isn't installed. Neither can the other shell browser specs.
- Increment 6, end to end and documents (AC-1, AC-2 and AC-6 in full; AC-9 and AC-14 across real containers). Tests:
  - `tests/EventDelivery/EventDelivery.EndToEnd` (3, all passing) runs the real runtime with real Podman, the pinned broker, and Calendar and Organisation images built from the workspace. Each test uses its own prefix and removes its containers, volumes, network and images.
    - **AC-2:** Organisation installed after Calendar holds an active and an inactive calendar bootstraps from Calendar's snapshot and matches Calendar exactly (id, name, active, retired). It then follows a rename. The runtime reports the broker `provisioned`, and its event list holds the `calendar.changed` envelope with no other fields. Organisation reports `events: connected`. This proves widget containers reach the broker through the `broker` alias with their own credentials.
    - **AC-1:** a location uses a calendar; Organisation's container is stopped, the calendar retired in Calendar, and the container started again. The location then needs attention.
    - **AC-6:** uninstalling Organisation removes its consumer on Calendar's stream and its broker login. Calendar's stream stays, and Calendar's next event still crosses the broker.
  - AsyncAPI 3.0 documents: `docs/events/calendars.asyncapi.json` and `docs/events/organisation.asyncapi.json`. `AsyncApiTests` in `tests/Calendar/Calendars.Tests` (54) and `tests/Organisation/Organisation.Tests` (11) check two things:
    - the messages are exactly the manifest's published types;
    - each payload schema's property names, nested `details` included, match the payloads the widget really writes to its outbox.

    Renaming one schema property makes the Organisation test fail, as expected.
  - Scripts:
    - `scripts/Prepare-EventsScenario.ps1` prepares the shell with Calendar and Organisation releases (contract version 2), and the F5 configuration "Events scenario (Calendar and Organisation)" uses it.
    - `scripts/Prepare-OrganisationScenario.ps1` gains `-SkipShell`.
    - `scripts/Test-EventsQa.ps1 -Package` passed on 2026-12-09 (`TestResults/2026-12-09/events-qa/run-af77c787…`). Results: Widget.Contracts 113, Widget.Events 21, Runtime.Domain 65, Runtime.Infrastructure 19, Runtime acceptance event scenarios 8, Calendar domain 113 and HTTP 54, Organisation domain 102, infrastructure 9 and HTTP 11, end to end 3, Organisation UI 26 and shell unit 84. The scenario was also prepared.
    - The first QA run failed in `PodmanEventBrokerTests`: the NATS client reported "no responders" by throwing while serving was still subscribing, and the test only handled the other form. The test now treats both as "not yet", as the library already does.
- Not yet verified: the developer-tools Playwright spec and a manual check inside the shell in Chrome. The Chrome channel isn't installed on this machine.

- Paged snapshots (People slice 2, 2026-12-12): the consumer requests pages until it has them all and applies them in one transaction from the earliest position; the runtime relays `?page=n`. Tests in `Widget.Events.Tests`, `Widget.Contracts.Tests`, `Runtime.Tests`, `Runtime.Infrastructure.Tests` and `EventSnapshots.feature`; end to end in `PeopleOrganisationTests` (see the [People widget verification](people-widget.md#verification)).

## Usage guide

[Events Usage](../vault/Events%20Usage.md): starting the events scenario, what happens at install, stop and uninstall, developer tools, the AsyncAPI documents, checks and limits.
