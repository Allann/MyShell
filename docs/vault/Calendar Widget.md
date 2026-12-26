---
status: in-progress
status_date: 2026-12-26
---
# Calendar Widget

Requested: a more complex widget based on `M:/Shell/Plugin/Calendars`, excluding the organisation parts.
This extends [[Project Goal]] with a substantive independent widget beyond the calculator.
Full non-organisation scope is confirmed; the [feature agreement](../features/calendar-widget.md) defines acceptance and status.

## Reference findings

- The source covers jurisdictions, public-holiday definitions/calculation, observed/substitute dates, working-day/time-zone calendars and calendar holidays.
- Calendar ownership, organisation selectors/resolution and associated integration are organisation-specific and excluded by the request.
- The source is reference material; its dependencies, architecture, documentation claims and domain rules are not automatically adopted.

## Agreed scope foundation

- Standalone calendars retaining working days, time zones and calendar holidays, without organisation ownership.
- Confirmed by the owner: the reference assigns calendars to organisation sites; this widget must not include that assignment functionality.
  Exclude organisation and site identifiers, selectors, resolution services and integration dependencies.
  Decided 2026-12-07: Calendar will publish events (calendars created, changed and retired; working days and holidays per calendar and year) so consumers such as Organisation and Leave keep their own copies.
  This extends the agreed scope and needs adding to the [feature agreement](../features/calendar-widget.md) before implementation.
  Deferred 2026-12-09 to the platform event-delivery feature; Organisation's first slice uses sample calendars instead (see [Organisation delivery slices](../features/organisation-widget.md#delivery-slices)).
  Agreed 2026-12-09 in the [event-delivery agreement](../features/event-delivery.md): Calendar publishes `calendar.created`, `calendar.changed` and `calendar.retired` (id, name, active state, version) and serves a snapshot; **Retire** replaces **Delete** for calendars; working days and holidays are not published in that slice.
  Developed 2026-12-09: retire, **Show retired**, the transactional outbox of calendar facts and `/api/snapshot` are built and tested (see [[Calendar Usage]]). Publishing to the broker is not built yet, and the browser check is outstanding.
  Gap 2026-12-07: the agreed [[Identifiers]] rules require UUIDv7 entity ids; Calendar issues random (v4) GUIDs today, and aligning it is pending. Agreed 2026-12-09: new records get UUIDv7 ids in the event-delivery slice; existing ids are kept.
  Developed 2026-12-26: working days and holidays per calendar and year are published for this year and the next two (`calendar.workingYearChanged`), for [[Leave Usage|Leave]].
  Agreed 2026-12-07: the location-to-calendar link lives in the [Organisation widget](../features/organisation-widget.md), so Calendar stays unaware of organisations; see [[HR Shared Data]].
- Jurisdiction and public-holiday rule management, date generation/preview and calendar presentation based on the reference's non-organisation concepts.
- Use the current [[Widget Contract]], bundled [[Widget SDK]], MVVM presentation and [[Backend Engineering Standards]].
  Domain capabilities remain headless-testable.
- Do not modify the owner's current runtime work or introduce organisation-plugin references.
  Use stateless backend capabilities and widget-owned durable storage; the local persistence adapter is an engineering choice, not an ecosystem-wide storage policy.

Owner confirmation: “yes. the other implementation assigns calendars to organistion sites, and I don't need that functionality.”

## Full calculation scope

~~Proposed: defer lunar and custom rules to reduce the first delivery.~~ The owner rejected this reduction: include the complete non-organisation functionality to exercise the platform.
This includes fixed-date, relative-weekday, Easter-based, Chinese/Islamic/Hebrew lunar and custom formula/conditional/composite rules, substitutions, management and generation/preview workflows.

Port the existing C# logic and adapt it to the current contract/SDK/MVVM structure.
Resolve reference inconsistencies with tests; do not drop features or blindly preserve known approximations, placeholder branches and silent error fallbacks.

## Australian sample data and holiday semantics

Agreed 2026-12-06 (AC-21–AC-26 in the [feature agreement](../features/calendar-widget.md)):
- A developer-only **Load Australian holidays** command loads Australia, its eight states and territories, their holiday rules and an "Aussie" calendar, to test the data side without manual entry.
  Developer-only commands are a contract addition; see [[Shell Contributions]].
- ~~A jurisdiction requires a time zone.~~ A jurisdiction's time zone is optional: holidays are whole days, and Australia spans several zones.
  A smaller jurisdiction's zone supersedes its parent's; calendars still require one.
- A calendar also lists its jurisdiction's descendants' holidays, labelled by jurisdiction; only its own chain decides working days.
- Australian substitution: weekend holidays usually stay holidays and gain an additional weekday (`additionalMonday`), and substitutes skip weekdays already taken (Christmas Saturday and Boxing Day Sunday give Monday and Tuesday).
  The ACT's Anzac Day instead moves to Monday and keeps the Sunday as an additional holiday (`moveToMondayWithAdditionalWeekend`, agreed 2026-12-06; see AC-25).

[[Widget Presentations]] · [[Widgets]] · [[Ecosystem Map]]
