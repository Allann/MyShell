---
status: in-progress
status_date: 2026-12-26
---
# Events Usage

[Event delivery](../features/event-delivery.md) lets widgets share facts without calling each other.
It advances the [[Project Goal]]: HR widgets stay independent but agree.
The first slice is Calendar → Organisation: Organisation's calendar list follows Calendar.
People slice 2 adds People ↔ Organisation: each follows the other (see "People and Organisation").
See [[Events and Commands]] for the concepts.

## Start the scenario

Prerequisites are as in [[Shell Usage]], plus the `myshell-spike` Podman machine.
In VS Code choose **Events scenario (Calendar and Organisation)**, then press F5.
Or prepare it from the repository root:

```powershell
powershell.exe -NoProfile -ExecutionPolicy Bypass -File scripts/Prepare-EventsScenario.ps1
```

This prepares the shell in `artifacts/events-scenario`, with Calendar and Organisation releases under `releases/`.
While the runtime runs, install Calendar first, add calendars, then install Organisation:

```powershell
Copy-Item -LiteralPath artifacts/events-scenario/releases/calendars -Destination artifacts/events-scenario/approved -Recurse
Copy-Item -LiteralPath artifacts/events-scenario/releases/organisation -Destination artifacts/events-scenario/approved -Recurse
```

## What happens

- **Broker.**
  When the first widget declaring events installs, the runtime starts a NATS JetStream broker in Podman.
  It runs as `<prefix>-broker` on its own network, `<prefix>-events`, and only the loopback address can reach it from the host.
  Each widget gets its own login, which may publish only its own events and read only its own queues.
  - Without any widget declaring events, no broker is started.
  - Calculator, which declares none, installs exactly as before.
- **Organisation joins after Calendar.**
  On first start, Organisation asks the runtime for Calendar's snapshot and makes its calendar list exactly that.
  - A calendar a location still uses but that has gone from Calendar is kept by name and flagged.
  - Organisation then follows `calendar.created`, `calendar.changed` and `calendar.retired`: new names and "(inactive)" appear within seconds.
- **Organisation stopped.**
  Events wait for it in the broker.
  A calendar retired meanwhile flags its locations with **Needs attention** once Organisation starts again.
- **Organisation uninstalled.**
  Its login and its queue of waiting events are removed.
  Calendar keeps publishing.
- **Calendar reset or reinstalled** (2026-12-26).
  Organisation and Leave notice from the first event of the new installation, or at once when they have a copy from before this was added, and take Calendar's snapshot again.
  A calendar that is gone stays on the locations using it, marked **Needs attention: calendar retired**; unused ones disappear.
- **Broker down.**
  Both widgets keep working.
  Their `/health` reports `"events": "disconnected"`, and waiting events are delivered in order once the broker is back.

## People and Organisation

Run them together in the [[Default Scenario Usage|Default scenario]].
- **People follows Organisation's** `reportingLine.changed` and `designation.changed`: manager visibility and HR rights (see [[People Usage]]).
- **Organisation follows People's** `person.*`: names, dates, departures and deletions (see [[Organisation Usage]]).
- **Leave follows both** (2026-12-25): People's `person.*`, and Organisation's units, positions, placements, reporting lines, work calendars and designations (see [[Leave Usage]]).
- **Leave follows Calendar's** `calendar.*` (2026-12-26): each calendar's working days and holidays for this year and the next two (see [[Leave Usage]]).
- **Leave and Organisation follow People's** `login.linked` and `login.unlinked`: which login is whose (2026-12-24; see [[Authentication Usage]]).
- **Either order.**
  Whichever installs second bootstraps from the other's snapshot.
  People's snapshot is paged, so a consumer asks for page 1, 2, … until it has them all, then applies them in one transaction from the earliest page's position.
  The runtime relays the page asked for as `?page=n`.
  Single-page snapshots, such as Calendar's and Organisation's, work as before.

## Watch it in developer tools

Open **Developer tools** in the shell (see [[Shell Usage]]).
Each widget lists what it publishes and consumes, and the broker's provisioning state.
**Events** lists recent events: time, source, type, sequence and id, never their contents.

## Event documents

Each publisher's events and payloads are described in AsyncAPI 3.0:
- [Calendar](../events/calendars.asyncapi.json)
- [Organisation](../events/organisation.asyncapi.json)
- [People](../events/people.asyncapi.json)
- [Leave](../events/leave.asyncapi.json)

Each document also declares what the widget consumes (`x-consumes`) and the snapshot it serves (`x-snapshot`).

Tests fail if a document drifts from the widget's manifest or from the payloads the widget actually sends.

## Checks

```powershell
powershell.exe -NoProfile -ExecutionPolicy Bypass -File scripts/Test-EventsQa.ps1 [-Package]
```

The script runs every event-delivery suite from clean builds: the contract, the delivery library against a real broker, the runtime's broker, Calendar, Organisation, and the end-to-end tests with real containers.
It keeps the evidence under `TestResults/<date>/events-qa`.
`-Package` also prepares the scenario.

## Limits

- Not yet checked by hand in the shell in Chrome, and the shell's browser tests can't run on this machine (Chrome isn't installed).
- People doesn't exist yet, so Organisation's people still come from its sample.
- Only Calendar's resets are noticed.
  After People or Organisation is reset, the widgets following them can keep old data.
- The record of applied events in each widget grows without pruning.
- Events published while the runtime is stopped are delivered, but developer tools only show events seen since the runtime started.

[[Usage Index]] · [[Ecosystem Map]]
