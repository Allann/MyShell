---
status: discussed
status_date: 2026-12-05
---
# Widget Cooperation

- Widgets share resources, knowledge, and actions.
- Agreed clarification, 2026-12-05: widgets store and own their data.
  A widget does not guarantee it will be running; consumers that depend on its data must ingest and store their own version.
  How that data is published, versioned and retired is agreed in [[Data Sharing]] (2026-12-07).
- Cooperation enables functionality across widget responsibilities.
- Unavailable dependencies disable only affected functionality.
- ~~Proposed: discover offered capabilities through common interfaces.~~ Agreed 2026-12-05: FDC3-style intents.
  A widget requests a named action; the shell resolves it to an installed widget declaring that intent.
  An app directory lists widgets with their intents and contexts.
  See [[Prior Art]].
- Proposed: distinguish required capabilities from optional enhancements.
  Agreed direction: dependents track providers dynamically (OSGi-style) rather than being torn down.
- ~~Open: the vocabulary and contracts for sharing.~~ Vocabulary starts from FDC3 contexts and intents; concrete contracts remain open.
- A hybrid call/event model and availability layer are proposed in [[Architecture Direction]].
- Agreed event/command availability behavior is recorded in [[Events and Commands]].

[[Ecosystem Map]] · [[Widgets]] · [[Shared Context]] · [[Widget Composition]]
