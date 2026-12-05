---
status: discussed
status_date: 2026-12-05
---
# Widget Composition

- A widget can be made of multiple widgets.
- Reuse existing functionality to build larger capabilities.
- Presentations can be owned by widgets consuming another widget's capabilities.
- Composed behavior can aggregate information across widgets.
- ~~Open: containment versus consuming another widget's capabilities.~~ Agreed 2026-12-05: compose by consuming capabilities through a declared dependency; bundling is a distribution convenience only (VS Code extension packs). See [[Prior Art]].
- Constituent widgets stay independently installed and own their data. Open: lifecycle when several composites share one constituent.

[[Ecosystem Map]] · [[Widgets]] · [[Widget Presentations]] · [[Widget Cooperation]]
