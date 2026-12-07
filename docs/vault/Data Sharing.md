---
status: agreed
status_date: 2026-12-07
---
# Data Sharing

Agreed 2026-12-07: how a widget's data is shared with widgets that keep their own copies.
Consumers keep working while the owner is stopped, and owners can change or retire data without breaking consumers they cannot see, which the [[Project Goal]] needs.

## Rules

1. Owners publish one versioned contract for each kind of data, documented in AsyncAPI (see [[Events and Commands]]).
   Consumers keep only the subset they need and map it into their own model.
2. Contracts change only by adding fields.
   A breaking change gets a new event version, published alongside the old one during an overlap period.
3. Published entities are retired with a tombstone event, such as `calendar.retired`, never hard-deleted.
   Old references still resolve to a name.
   Each consumer decides what retirement means for it, such as flagging records that need attention or blocking new use.
4. Hard deletion is only for legal erasure, through an erasure event that every consumer must act on by purging its copy.
5. Widgets declare the event types they consume, so the app directory can show an owner who uses its data before a retirement or contract change.
6. Deferred: per-record "in use" tracking through generic reference-held and reference-released events.
   This keeps owners such as Calendar unaware of what their consumers are.

Entities are referenced by entity id, never by business key; see [[Identifiers]].

Example: Calendar publishes `calendar.*` facts.
Organisation keeps only id, code, name and status, to pick and show calendars.
Leave keeps working days and holidays for each calendar and year.
Neither copies Calendar's rule definitions.

Prior art: Martin Fowler's event-carried state transfer, domain-driven design's published language and anti-corruption layer, data contracts, data mesh data products, consumer-driven contract tests (Pact) and master data management.

Open: the overlap period length, the manifest field for consumed events, and how erasure is verified.

[[Ecosystem Map]] · [[HR Shared Data]] · [[Identifiers]] · [[Widget Cooperation]] · [[Events and Commands]]
