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
- Developed 2026-12-05: the bridge part of the SDK, packaged as agreed in [[Widget SDK]]. The contract schema location is still open (see the [refactor prompt](../prompts/prior-art-alignment-refactor.md), question 3).
- Agreed: widgets declare required permissions; shell enforcement is deferred.
- Known concern, outside shell scope: approval process, admin roles, and permission policy.

[[Ecosystem Map]] · [[Security and Isolation]] · [[Widget Distribution]] · [[Development Workflow]]
