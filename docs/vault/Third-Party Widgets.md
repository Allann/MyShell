---
status: agreed
status_date: 2026-12-05
---
# Third-Party Widgets

- Other developers can contribute independently built widgets.
- ~~Design for potentially untrusted third-party widgets.~~ Superseded by admin-approved installation.
- Third-party widgets are untrusted until admins approve them into the installation folder.
- Agreed: the shell treats installed widgets as trusted; see [[Widget Distribution]].
- The ecosystem must not depend on its owner being the only developer.
- ~~Proposed: documented, versioned contracts and contributor guidance.~~ Agreed 2026-12-05: a published contract schema plus a small versioned widget SDK over `postMessage` (Teams/Office add-in style): identity token, theme, notifications, settings and intents. Scope of each SDK capability needs feature agreement. See [[Prior Art]].
- Developed 2026-12-05: the bridge part of the SDK, packaged as agreed in [[Widget SDK]]. ~~The contract schema location is still open (see the [refactor prompt](../prompts/prior-art-alignment-refactor.md), question 3).~~ Agreed 2026-12-05: a hand-written JSON Schema committed in `Widget.Contracts` is the single source of the widget contract (manifest, release and registry snapshot). TypeScript types are generated from it, and C# tests fail if the records or validation drift from it. Developed 2026-12-05 for the manifest and release: see [[Widget Contract]].
- Agreed 2026-12-05: the widget **manifest** (identity, version, views with commands, capabilities) is separate from the **release descriptor** (image, SHA-256, hosting: container port, health and manifest paths). Hosting is runtime-facing and leaves the manifest. Contract version stays 1: no real widgets need compatibility yet, so v1 is redefined rather than bumped. Developed 2026-12-05.
- Agreed: widgets declare required permissions; shell enforcement is deferred.
- Known concern, outside shell scope: approval process, admin roles, and permission policy.

[[Ecosystem Map]] · [[Security and Isolation]] · [[Widget Distribution]] · [[Development Workflow]]
