---
status: concept
status_date: 2026-12-07
---
# HR Shared Data

Proposed pattern for data that almost every HR widget refers to: people, organisation units, locations and reporting lines.
Not agreed.
It applies these agreed rules: each widget owns its data, consumers keep their own copy ([[Widget Cooperation]]), events reach stopped consumers and commands are never queued ([[Events and Commands]]), and context and intents are FDC3-style ([[Shared Context]]).

**The risk:** if every widget calls People and Organisation live, stopping either one breaks the whole HR suite.
If widgets read their databases directly, ownership is lost.
Either way the [[Project Goal]] fails.

## Pattern

1. **One owner per fact.** People owns who a person is.
   Organisation owns where they sit and who they report to.
   Leave owns their leave.
2. **Reference by entity id.** Immutable UUIDv7 ids issued by the owner; business keys such as employee numbers are labels only (agreed, see [[Identifiers]]).
   Consumers store the id, not a second editable copy.
3. **Owners publish facts.** CloudEvents through an outbox, versioned per entity.
   Events carry the *published profile* only; sensitive fields are never broadcast.
4. **Consumers keep a read-only replica** of just the fields they need, following the agreed [[Data Sharing]] rules (retire, never delete).
   They apply events idempotently and drop older versions.
5. **Bootstrap from a snapshot.** An owner offers its current state plus a stream position.
   A new consumer loads it, then follows events from there.
6. **Live calls are an enhancement.** Fresh detail comes from the owner when it is ready; otherwise the replica answers.
7. **Selection is context, not data.** For example `{type: "myshell.person", id: {personId}, name}`.
   The context carries ids and a display name only.
8. **Intents to act.** `ViewProfile`, `ViewOrgUnit`, `RequestLeave` resolve to whichever widget declares them.
9. **Contribute rather than centralise.** People's profile page has a panel slot.
   Leave fills it with a balance panel that Leave owns, so People never stores leave data.
10. **Derived facts are published once.** Organisation publishes each person's effective manager and work calendar, so consumers never re-implement those rules.
11. **Effective dating.** Organisation facts carry effective-from and effective-to dates.
    Future-dated changes are published when recorded, carrying their effective date (owner decision for Organisation, 2026-12-07).

```mermaid
flowchart LR
  P[People] -- person events --> O[Organisation]
  O -- reporting lines and designations, for visibility --> P
  P -- person events --> L[Leave]
  O -- placement, manager and work-calendar events --> L
  C[Calendar] -- calendar facts --> O
  C -- holiday facts --> L
  L -- leave events --> X[Later widgets]
```

## When a widget stops

| Stopped | Still works | Unavailable |
| --- | --- | --- |
| People | Org charts, leave requests and approvals using the replicas | Editing people; new hires appear only after People returns |
| Organisation | People; leave approvals using the last known manager | Restructures and new placements |
| Leave | People and Organisation | Leave actions and the leave panels they would show |

Open: authorization and roles; ~~snapshot mechanics~~ (agreed 2026-12-09 in the [event-delivery agreement](../features/event-delivery.md): runtime-relayed snapshot with a `sequence` position, once per source); how erasure is verified (the erasure rule itself is in [[Data Sharing]]).
See the [People](../features/people-widget.md), [Organisation](../features/organisation-widget.md) and [Leave](../features/leave-widget.md) specifications (all agreed; Leave on 2026-12-19).

[[HR Widget Catalogue]] · [[Shared Context]] · [[Widget Cooperation]] · [[Events and Commands]]
