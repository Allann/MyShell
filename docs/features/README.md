# Feature specifications

Agreed feature specifications live here as `<feature-slug>.md`.

The [ecosystem foundation catalogue](ecosystem-foundations.md) currently contains concept proposals from the previous-project review.
It is not an agreed feature specification or permission to implement those proposals.

The [Organisation](organisation-widget.md) and [People](people-widget.md) specifications were agreed on 2026-12-07; both have dependencies to resolve before implementation.
~~The [Leave](leave-widget.md) specification is a draft proposal under discussion.~~ ~~The [Leave](leave-widget.md) specification was agreed on 2026-12-19; slice 1 (standalone) is in progress.~~ The [Leave](leave-widget.md) specification was agreed on 2026-12-19; slice 1 (standalone) was developed the same day and its automated checks pass.
The [Default scenario](default-scenario.md) (one development scenario with every product widget installed) is developed (2026-12-11); a look in Chrome is pending.
The [Event delivery](event-delivery.md) specification (slice 1: Calendar → Organisation) was agreed on 2026-12-09.
~~The [Spatial workspace](spatial-workspace.md) specification was agreed on 2026-12-08; implementation is in progress.~~ The [Spatial workspace](spatial-workspace.md) was implemented on 2026-12-08; its automated tests pass and the owner's manual check (AC-20) is pending.
The [Display setups](display-setups.md) specification (monitor rules, saved places per display setup, Classic's theme in Spatial) was agreed and implemented on 2026-12-10. It changes parts of the spatial workspace's AC-4 to AC-7 and AC-14 to AC-17. Its automated tests pass; the owner's manual check (AC-15) and one implementation-time decision are pending.

The [Authentication](authentication.md) specification was agreed on 2026-12-24; slice 1 (verified identity in local mode) was developed the same day and its automated checks pass. Slice 2 (Keycloak sign-in for shared installations) followed on 2026-12-24; its automated checks pass and a manual pass with a real passkey is pending. Slice 3 (who may change Organisation and Calendar, and linking logins to people) was developed the same day; its automated checks pass.

Before implementation, follow the discovery and confirmation process in [the feature-delivery skill](../../.agents/skills/feature-delivery/SKILL.md), then use [the feature template](../../.agents/skills/feature-delivery/references/feature-template.md).

Specifications track agreed scope, acceptance criteria, test boundaries, verification results, and a link to the feature's usage guide.
