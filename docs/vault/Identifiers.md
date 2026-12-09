---
status: agreed
status_date: 2026-12-07
---
# Identifiers

Agreed 2026-12-07: how entities are identified within and across widgets.
Cross-widget references must survive renaming, renumbering and restructures, or stopping and changing widgets breaks other widgets' data, against the [[Project Goal]].

| Key | Example | Seen by | Changes? | Crosses widgets? |
| --- | --- | --- | --- | --- |
| Persistence key | a row id | the widget's storage code only | n/a | Never |
| Entity id | `0193f1c2-7a4e-7b3d-…` | machines: APIs, events, context, links | Never | Yes, the only cross-widget reference |
| Business key | employee number `E1234`, unit code `FIN-AP` | people | Yes | Only as a label or search term |

## Rules

1. Each entity a widget owns has an immutable UUIDv7 entity id ([RFC 9562](https://www.rfc-editor.org/rfc/rfc9562)), issued only by that widget.
2. Other widgets reference only the entity id.
   Persistence keys never leave the widget.
3. Entity ids never appear in the UI; screens show business keys and names.
4. Business keys are unique within their owner and may change; changes are published as events so other widgets' copies relabel.
5. Links and shared context carry the entity id, with business keys alongside as labels, for example `id: {personId: "0193f1c2-…", employeeNumber: "E1234"}` (see [[Shared Context]]).

Whether the persistence key equals the entity id is each widget's private choice.

## Why these choices

- **UUIDv7:** generated without coordination, so local and shared instances never collide; time-ordered, so it indexes well.
- ~~Random UUIDv4~~: works, but scatters index inserts.
- ~~ULID~~: the same idea, superseded by the UUIDv7 standard.
- ~~Content hashes~~: change when content changes; right for releases ([[Widget Distribution]]), wrong for identity.
- ~~Business keys as references~~: they change, breaking every holder.
- Short display encodings (YouTube-style) are only a way of writing an id, not a different kind of identity.

Prior art: Kimball surrogate versus natural keys, Data Vault hubs, master-data cross-references, and entity identity in domain-driven design.

Gap: the [[Calendar Widget]] issues random (v4) GUIDs today; ~~aligning it to UUIDv7 is pending~~ agreed 2026-12-09 to issue UUIDv7 for new records in the [event-delivery slice](../features/event-delivery.md), keeping existing ids.

[[Ecosystem Map]] · [[Shared Context]] · [[HR Shared Data]] · [[Events and Commands]]
