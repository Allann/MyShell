# Organisation widget

Status: Agreed, 2026-12-07; amended 2026-12-09 (slice 1 scope, AC-3a, AC-12; Calendar replica and sample for event delivery). Slice 1 developed; shell check pending. Event-delivery slice agreed. People feed (People slice 2) developed 2026-12-12; AC-11 verified end to end.
The owner confirmed shared understanding ("yes, confirmed") of this document on 2026-12-07, and of the 2026-12-09 amendments ("yes, confirmed").

Dependencies to resolve before implementation:
- Authorization: who may edit the structure.
  The owner has introduced a first visibility concept in the [People draft](people-widget.md).
  ~~Editing rights for Organisation remain undecided.~~ Decided 2026-12-09: in slice 1 any authenticated user may edit, as in Calendar; editing rights are deferred to the later authorization feature and must exist before shared-backend use with real HR data.
- Calendar events: Calendar must publish calendar facts, an addition to its [feature agreement](calendar-widget.md).
  Decided 2026-12-09: deferred to the event-delivery feature, together with Calendar's UUIDv7 alignment.
  In slice 1 the Calendar replica (id, code, name, status) is filled by labelled sample data and test fakes; Calendar is not changed.
  Amended 2026-12-09 ([event delivery](event-delivery.md)): the Calendar replica is fed by Calendar's snapshot and events; it holds id, name, active state, retirement and version, ~~and code~~ (Calendar calendars have no code); inactive calendars show "(inactive)" without flagging locations; Calendar's snapshot is authoritative, keeping a calendar still in use but missing from it by name and marked retired.
- Event delivery between widgets (found 2026-12-09): no product widget publishes or consumes events yet; broker delivery exists only in the [validation spike](../vault/Validation%20Spike%20Usage.md).
  This becomes a separate platform feature (see Delivery slices).

## Delivery slices

Decided 2026-12-09 ("yes, as recommended"):
- **Slice 1, Organisation standalone**, built like the [Calendar widget](calendar-widget.md): widget-owned SQLite storage, headless capabilities, views and a developer-only sample-data command.
  It covers units, positions, locations, placements, the reporting-line rule, as-at views and designations.
  Published facts are written to Organisation's own outbox and verified there.
  The People and Calendar replicas are fed by sample data and test fakes, not by live widgets.
- **Later, a platform event-delivery feature** (broker, catch-up for stopped consumers, snapshots), shared by Calendar, People, Leave and Organisation.
  AC-1's event-seeded replica, AC-9, AC-10 and AC-11 stay unverified until it lands, so Organisation is not complete before then.
  Agreed 2026-12-09: its first slice is the [event-delivery agreement](event-delivery.md), Calendar → Organisation. It verifies AC-1's replica for calendars and AC-9; AC-10 (shell context) and AC-11 (People) stay unverified.

Slice 1 views (decided 2026-12-09), each with an "as at" date defaulting to today and declared Refresh/New commands:
1. **Structure**: an expandable unit tree with positions and occupants, marking head positions, acting cover, job shares and vacancies. This is the slice 1 org chart; a graphical chart comes later.
2. **Unit**: positions, placements, linked locations and designation, with unit and position editors.
3. **Locations**: the location tree with own or inherited calendar and linked units.
4. **Reporting line**: a person and date give the managing position, current managers and each step of the reporting-line rule.

## Problem and outcome

HR widgets need to know where a person sits and who they report to, now and on a given date.
Organisation owns the structure and people's places in it, and it publishes reporting lines so that Leave, and later Timesheets and Approvals, get an approver without re-implementing the rules.
This advances the [Project Goal](../vault/Project%20Goal.md) by turning a shared structure into knowledge that others consume, rather than data they all copy and interpret.

## Agreed scope

Organisation has two views, which meet at the person (agreed 2026-12-07, see Decisions):
- **Logical: units and positions.** The management structure that says which positions exist, where they belong and which position each reports to.
- **Physical: locations.** Places, which say where people work.

People report to a position, not to a person (agreed 2026-12-07).
When someone acts in a position, for example while its occupant is on long service leave, the position's direct reports need no change.

Included:
- Organisation units in a hierarchy with a type (company, division, department or team), effective-dated so you can view the organisation as it stood on any date.
- Positions: each belongs to one unit and has a code, a title and an FTE, effective-dated.
  One position per unit can be marked as the unit's head.
- Unit designations (amendment, 2026-12-07): a unit can carry a named designation, such as `HR`, at most one unit per designation at a time.
  Everyone filling a position in that unit, including acting occupants and job-sharers, holds the designation for those dates.
  Other widgets use designations for roles, so a role follows positions, not named people.
- Reports to: a position can name the position it reports to explicitly, as an optional override of the unit rule (agreed 2026-12-07).
  ~~Reports to: a placement can name the person it reports to explicitly.~~ Superseded 2026-12-07: reporting is position to position.
- Locations in their own hierarchy with a type (for example site, building or floor), each with a name, an address and an optional time zone, also effective-dated.
- A location's calendar: an effective-dated reference to a Calendar widget calendar, so working days and public holidays follow where a person works.
  A location without its own calendar inherits the nearest ancestor's (agreed 2026-12-07).
- A declared many-to-many relationship between units and locations: the locations a unit operates at, effective-dated.
- Placements: a person filling a position at a location, with start and end dates, an FTE share, a type (substantive or acting) and a primary flag.
  Several substantive placements can share a position (a job share) when their FTE shares together do not exceed the position's FTE (agreed 2026-12-07).
  An acting placement names the substantive placement it covers, or covers a vacancy.
  The location must be one the position's unit operates at on the placement's dates.
  A person may hold several placements, one of them primary.
  ~~Placements: a person in a unit at a location, with a role title and FTE.~~ Superseded 2026-12-07: the unit, title and FTE belong to the position.
- ~~Unit managers: one placement per unit marked as that unit's manager.~~ Superseded 2026-12-07 by head positions.
- Reporting-line resolution: who manages a given person on a given date.
- An org chart and unit views shown as at a chosen date, and a developer-only command to load sample structure.

Excluded:
- Position funding and budgets (a later widget).
  ~~Position control and funding (a later Positions widget).~~ Superseded 2026-12-07: positions themselves are part of Organisation.
- Cost centres and financial structures.
- ~~Calendar assignment to locations, unless the owner decides otherwise.
  It was excluded from Calendar, and Leave proposes its own person-to-calendar link instead.~~
  Superseded 2026-12-07: locations link to calendars (see Decisions).
  The link lives in Organisation; Calendar itself still knows nothing about organisations or locations.

## How shared context works for Organisation

Follows [HR Shared Data](../vault/HR%20Shared%20Data.md) and [Data Sharing](../vault/Data%20Sharing.md).

- **Owns:** units, positions, locations, both hierarchies, the unit–location relationship, location calendar links, placements and head-position flags.
  Placements and reporting lines belong here, not in People or a separate Employment widget (agreed 2026-12-07).
- **Identifiers** ([Identifiers](../vault/Identifiers.md)): UUIDv7 entity ids for units, positions, locations and placements, never shown on screen.
  Business keys are unit, position and location codes, unique within Organisation and changeable.
- **Consumes Calendar:** a replica of calendar ids and names, so a location can pick a calendar while Calendar is stopped.
  The owner decided on 2026-12-07 that Calendar publishes events; Organisation keeps only the subset it needs.
- **Consumes:** People's events, held as a replica of published profiles and, since 2026-12-24, login links.
  It bootstraps from People's snapshot.
  Placements reference person ids.
  The people picker reads the replica, so it still works while People is stopped.
- **Reacts:** on `person.departed`, it ends that person's open placements on the end date, leaving their positions vacant, and publishes the changes.
- **Publishes:** `orgUnit.created`, `orgUnit.changed`, `orgUnit.moved`, `orgUnit.closed`, `position.created`, `position.changed`, `position.closed`, `location.created`, `location.changed`, `location.moved`, `location.closed`, `unitLocation.added`, `unitLocation.removed`, `placement.started`, `placement.changed`, `placement.ended`, and the derived `reportingLine.changed` (person, managing position, the people currently managing, effective date) and `workCalendar.changed` (person, effective calendar from their primary placement's location, effective date) and `designation.changed` (person, designation, held or not, effective date).
  It also offers a snapshot with a stream position.
- **Live query (enhancement):** `ManagerOf(person, date)` and `MembersOf(unit, date)`.
  Consumers fall back to their replica of `reportingLine` facts.
- **Context:** broadcasts `myshell.orgUnit`, `myshell.position` and `myshell.location`.
  It listens for `myshell.person` and highlights that person's placements.
- **Intents handled:** `ViewOrgUnit` and `ViewPosition`.
  It contributes a "Placements" panel to People's profile view.
- **Contribution slot:** the unit view has panels other widgets fill, such as Leave's "Who's away".
- **When Organisation is stopped:** approvals use the last published manager, and restructures and placements wait until it returns.

## Reporting-line rule

1. Start from the position of the person's primary placement on date D.
2. The managing position is that position's explicit "reports to", if it has one.
   Otherwise it is the head position of its unit.
   If the position is itself the head, or the unit has no head, walk up the parent units to the next head position.
3. The managers are everyone filling the managing position on D; with a job share there can be several, and any one of them may act as manager.
   An acting placement replaces the substantive placement it covers for its dates.
4. If the managing position is vacant on D, escalate: repeat step 2 from the vacant position until a filled position is found (agreed 2026-12-07).
5. If the top is reached without finding anyone, there is no manager, and consumers route to their own fallback (for example HR administrators).

Changing who fills or acts in a position publishes `reportingLine.changed` for its direct reports automatically; their own records are untouched.

## Acceptance criteria

- AC-1: Organisation is an independently packaged widget.
  It starts and is tested without People running, using a replica seeded from events.
- AC-2: Create, rename, move and close units with revision checks.
  Reject cycles and duplicate unit codes.
  Changing a unit's code keeps its entity id and every reference to it.
  A unit cannot close while it has open location links (added 2026-12-09).
  A unit cannot be closed while it has open positions or open child units.
- AC-2a: Create, change and close positions with revision checks and unique position codes.
  Each unit has at most one head position on any date.
  A position cannot be closed while it has open placements or other positions report to it.
- AC-3: Viewing the structure as at date D shows exactly the units, positions, parents and placements effective on D.
- AC-3a (added 2026-12-09): Every edit of a unit, position, location or placement either changes it from an effective-from date, leaving earlier versions unchanged, or corrects one existing version in place.
  A change from a date applies the fields it changes to every later recorded version too; those versions keep their other values.
  Both check revisions and publish facts carrying their effective date; a correction to a past period republishes the derived facts it changes for each affected person.
- AC-4: A placement must reference a person known to the replica and active on its start date, and a position open on its dates.
  A person has at most one primary placement on any date.
  ~~A position has at most one substantive and one acting placement on any date.~~ Superseded 2026-12-07 by job shares:
  the FTE shares of a position's substantive placements on any date must not exceed the position's FTE, and each substantive placement is covered by at most one acting placement at a time.
- AC-4a: Create, rename, move and close locations with revision checks, rejecting cycles.
  A location cannot be closed while open placements or unit links use it.
- AC-4e (added 2026-12-26, "yes, show the full location path everywhere"): Outside the Locations tree, a location is shown by its full path, largest place first: "Brisbane › Tower One › Level 10".
  This covers a unit's linked locations, the Placements table, the location and parent-location choices, and the unit's location names in the view state.
  Choices end with the location's code and are sorted by path.
  The path uses the names and parents in force on the As at date, and starts at the highest location open on that date.
- AC-4b: A unit can be linked to several locations and a location to several units, including a unit with no placements yet.
  A placement whose location is not linked to its position's unit on the placement's dates is rejected.
  A unit–location link cannot be removed while open placements depend on it.
- AC-4c: A location can reference a calendar known to the Calendar replica.
  A location's effective calendar on date D is its own, or else its nearest ancestor's.
  A person's work calendar on date D is the effective calendar of their primary placement's location on D.
  Changing a parent's calendar publishes `workCalendar.changed` for everyone placed under it who inherits it, and for no one with a closer calendar of their own.
  Any change to it publishes `workCalendar.changed` for each affected person and for no one else.
- AC-4d: When `calendar.retired` arrives, locations using that calendar are flagged as needing attention and keep showing its name.
  A retired calendar cannot be newly assigned (see [Data Sharing](../vault/Data%20Sharing.md)).
- ~~AC-5: Each unit has at most one manager placement on any date.~~ Superseded 2026-12-07 by AC-2a's head position.
- AC-6: `ManagerOf` follows the reporting-line rule, including an explicit "reports to", a head position's own manager, a unit with no head, an acting occupant, a job-shared managing position (all occupants returned), and an organisation with no head at all.
- AC-6a: An explicit "reports to" must name a position open on the position's dates, never the position itself, and must not create a reporting loop.
  ~~An explicit "reports to" must name a person active on the placement's dates, never the person themselves.~~ Superseded 2026-12-07: it names a position.
- AC-6c: When the managing position is vacant, the manager is whoever fills the next managing position up the chain.
  Filling the vacancy later publishes `reportingLine.changed` for the affected people.
- AC-6b: Starting an acting placement in a manager's position changes the effective manager of its direct reports for the acting dates, without any change to their placements or positions.
- AC-7: Any change that alters someone's effective manager publishes `reportingLine.changed` for each affected person and for no one else.
- AC-7a: A change recorded today with a later effective date is published immediately, carrying its effective date.
  Derived `reportingLine.changed` and `workCalendar.changed` facts for that date are published at the same time.
  Changing or withdrawing a future-dated change publishes the correction.
- AC-8: Receiving `person.departed` ends that person's open placements at the end date and leaves their positions vacant.
  Duplicate or older events change nothing.
- AC-9: A consumer that loads the snapshot and then applies events agrees with Organisation's view, as at any date.
- AC-9a (amendment, 2026-12-07): A unit can be given a designation such as `HR`; giving it to a second unit while one holds it is rejected.
  Starting or ending a placement in that unit, including acting placements, publishes `designation.changed` for that person.
  Moving the designation to another unit publishes it for everyone who gains or loses it.
- AC-10: Selecting a unit or position broadcasts its context.
  `ViewOrgUnit` and `ViewPosition` open them.
  The Placements panel appears on People's profile while both widgets are ready.
- AC-11: With People stopped, the org chart, the people picker and placement editing for known people still work.
- AC-12 (added 2026-12-09): A developer-only **Load sample organisation** command loads a fictional company: Company → three divisions → departments → teams, a "People & Culture" unit designated `HR`, Brisbane (site → building → two floors without their own calendar) and Paris locations, sample "Aussie" and "France" calendars and about 25 sample people in the replicas, labelled as sample data.
  It includes an explicit "reports to" from a Brisbane position to a Paris position, a job-shared head, an acting manager covering long service leave, a vacant head that escalates, a head reporting to its parent unit's head, and a future-dated restructure.
  Running it again creates nothing new: records match by code and existing records are not changed.
  Amended 2026-12-09 ([event delivery](event-delivery.md)): ~~sample "Aussie" and "France" calendars~~ the sample creates no calendars; Brisbane is given the replica calendar named **Aussie** when known (from Calendar's Australian sample), otherwise no calendar, and Paris none.

## Test boundaries

Headless tests of the capabilities and events, with a fake People event stream.
Table tests for the reporting-line rule, including acting and vacant positions.
View-model tests for the org chart and as-at navigation.
A cross-widget test proves the People-stopped behaviour.

## Decisions

- 2026-12-07: the owner identified two main parts, a physical view and a logical view, which are locations and units, with a many-to-many relationship between them.
- 2026-12-07: the owner accepted the recommendation ("as recommended") that the unit–location relationship is declared, not derived from placements, and that each placement's location is checked against its unit's locations.
  Consequence: a new or empty unit can already have locations, and moving a person to a site their unit does not yet use means adding that site to the unit first.
- 2026-12-07: the owner decided that a location links to a Calendar ("yes"), so public holidays follow where a person works.
- 2026-12-07: the owner decided that Organisation owns placements and reporting lines.
- 2026-12-07: the owner decided a placement can name an explicit "reports to" ("reports to is better").
  Their example: they work in Brisbane and their manager is in France.
  Units are logical, so the unit-based rule already handles different locations; explicit "reports to" covers a manager outside the person's unit chain.
- 2026-12-07: the owner refined this: "people don't report to a person, they report to a person in a position, so if the manager goes on long service leave another person can fill that position, and no change is needed in the direct reports."
  "Reports to" is an optional override of the unit rule and names a position.
  Positions therefore become part of Organisation, and a placement is a person filling a position, either substantively or acting.
- 2026-12-07: the owner decided to allow job shares: several substantive placements in one position, within its FTE.
  A job-shared managing position gives several managers, any one of whom may approve.
- 2026-12-07: the owner decided that future-dated changes are published immediately with their effective date, so consumers can plan against them and no scheduler is needed.
- 2026-12-07: the owner decided that a location without its own calendar inherits its parent location's.
- 2026-12-07: the owner agreed that a vacant managing position escalates to the next filled managing position up the chain, with the HR fallback only at the top.

- 2026-12-07, amendment after agreement: the owner decided "HR is not people, it's like managers, therefore it's positions inside a specifically named unit within the organisation."
  Organisation gains unit designations and publishes `designation.changed`; People uses the `HR` designation.
- 2026-12-09: the owner chose to build Organisation next, before People and Leave, working independently of both.
- 2026-12-09: the owner accepted delivering Organisation standalone first, with cross-widget event delivery as a separate platform feature (see Delivery slices).
- 2026-12-09: the owner accepted that any authenticated user may edit the structure in slice 1, deferring editing rights to the authorization feature ("yes, as recommended").
- 2026-12-09: the owner deferred the Calendar events amendment to the event-delivery feature ("as recommended"); slice 1 seeds the Calendar replica from sample data and test fakes.
- 2026-12-09: the owner agreed the four slice 1 views and a tree-based org chart, with a graphical chart later ("as recommended").
- 2026-12-09: the owner agreed that edits change a record from an effective-from date by default, with a separate "correct a version" action for mistakes (AC-3a, "as recommended").
- 2026-12-09: the owner agreed the sample organisation and its rerun behaviour, matching Calendar's sample command (AC-12, "as recommended").
- 2026-12-09: the owner decided that fields changed from a date carry forward through later recorded versions ("as recommended"; open question 9).
- 2026-12-09: the owner decided a unit cannot close while it has open location links ("as recommended"; open question 10).
- 2026-12-12: the owner decided, for [People slice 2](people-widget.md#delivery-slices), that the snapshot gains derived `reportingLines` and `designations` sections (every person's dated timeline, from the code that publishes `reportingLine.changed` and `designation.changed`); existing snapshot fields are unchanged ("yes, as recommended").
- 2026-12-12: the owner decided how People's facts apply ([People slice 2](people-widget.md#delivery-slices)): registered, profile and employment changes update the person replica; `person.departed` keeps AC-8; a re-hire updates start and end without restoring ended placements; `person.deleted` hides the person from the picker and blocks new placements, while existing placements stay, marked "(deleted)", with nothing ended or published automatically ("yes, as recommended").
- 2026-12-12: the owner decided People's snapshot is authoritative ([People slice 2](people-widget.md#delivery-slices)): after bootstrap the person replica is exactly People's published profiles; a missing person still referenced by a placement is kept by name, marked "(unknown to People)" and hidden from the picker; an unreferenced one is dropped ("yes, as recommended").
- 2026-12-12: the owner decided the sample never writes to a replica its source feeds ([People slice 2](people-widget.md#delivery-slices)): once bootstrapped from People, it adds no people and fills sample positions only with people People knows who are active on its baseline, skipping and counting the rest; before that it seeds people as in slice 1 ("yes, as recommended").
- 2026-12-24: the owner decided who may change Organisation: HR, and the installing administrator until someone who holds `HR` has a linked login. Everyone signed in may read it, and managers ask HR. This replaces the slice 1 rule that any authenticated user may edit. See [Authentication](authentication.md).

## Open questions

1. ~~Should placements and reporting lines belong to Organisation, which is what this draft recommends, or to People, or to a separate Employment widget?~~ Resolved 2026-12-07: Organisation.
2. ~~Is a manager always derived from the unit, or can a placement name an explicit "reports to" person (a matrix organisation)?~~ Resolved 2026-12-07: explicit "reports to" is supported.
   ~~Still open: is it an optional override of the unit rule (as drafted), or required on every placement?~~ Resolved 2026-12-07: an optional override, naming a position.
3. ~~Are locations needed in the first slice?~~ Resolved 2026-12-07: yes, as the physical view.
4. ~~When a restructure is future-dated, is it published at once, or only when it takes effect?~~ Resolved 2026-12-07: published immediately, carrying its effective date.
5. ~~Should a location link to a Calendar or jurisdiction, so public holidays follow where a person works?~~ Resolved 2026-12-07: yes, to a Calendar.
6. ~~Does a child location without its own calendar inherit its parent's (for example a floor using its building's calendar)?~~ Resolved 2026-12-07: yes, from the nearest ancestor.
7. ~~When the managing position is vacant, with no substantive or acting occupant, who is the manager?~~ Resolved 2026-12-07: escalate up the chain; HR fallback only at the top.
8. ~~Can a position be shared by more than one substantive occupant (a job share)?~~ Resolved 2026-12-07: yes.
9. ~~When a change from date D lands before a version already recorded for a later date, does the later version keep its own values, or take on the fields changed at D?~~ Resolved 2026-12-09: the changed fields carry forward through later versions, which keep their own changes.
   Example: a rename from 1 March is recorded, then a move from 1 February; from 1 March the unit has both the new name and the new parent.
10. ~~Can a unit close while it still has open location links?~~ Resolved 2026-12-09: no; links must be ended first (`OpenUnitLinks`), mirroring AC-4a for locations.

## Verification

Slice 1 in progress (2026-12-09). `tests/Organisation/Organisation.Domain.Tests` (95 tests, all passing): creating units with unique codes and open parents, changing from a date with revision checks, cycle rejection, history kept and changed fields carried forward through later versions, correcting one version in place with the same validation, creating, changing (with carry-forward), correcting and closing positions with unique codes, one head per unit and a positive FTE; units blocked from closing by open positions; explicit "reports to" naming an open position, never itself and never forming a loop, including loops created by moving a unit; positions blocked from closing while another reports to them; the structural managing position (reporting-line rule step 2); locations created, changed, corrected and closed with unique codes, open parents, no cycles and no open child locations or unit links; unit–location links (many-to-many, dated, no overlaps, blocking either side from closing); the Calendar replica with known-calendar checks, inheritance from the nearest ancestor, retirement flags and stale-fact rejection; placements started, changed, corrected and ended, needing a known person active on the start date, an open position and a location linked to its unit, with one primary per person, substantive job shares within the position FTE, acting cover of one substantive placement in the same position or of a vacancy, and open placements blocking position and location closure and link removal; the People replica, with `person.departed` ending open placements and stale facts ignored; the full reporting-line rule (explicit "reports to", unit head, head above, headless units, acting replacing the covered occupant, job-shared managers, escalation past vacancies, no head anywhere, and the steps taken); unit designations unique at a time and held by everyone filling a position in the unit; each person's work calendar; the sample organisation (AC-12: every agreed case, 25 labelled sample people, ~~two labelled calendars,~~ reruns that create and change nothing even on a later day or after edits); and published facts, derived by comparing the structure before and after each change: entity facts for units, positions, locations, links and placements with their effective dates, future-dated changes and corrections published at once, and `reportingLine.changed`, `workCalendar.changed` and `designation.changed` only for the people whose value changes, including when it changes back, and closing units blocked by open child units (AC-2 to AC-4d, AC-6 to AC-7a, AC-8 and AC-9a in the domain; storage, the outbox and HTTP are covered by the suites below).
`tests/Organisation/Organisation.Infrastructure.Tests` (6 tests, all passing, real SQLite): accepted changes are durable with their facts recorded in order in the outbox in the same transaction, rejected changes write nothing, the snapshot carries the stream position to follow facts from, concurrent edits from one revision let exactly one win, every kind of record survives a round trip, and facts are published as plain JSON.
`tests/Organisation/Organisation.Tests` (6 tests, all passing, in-process host with real SQLite): the manifest declares the Structure, Unit, Locations and Reporting line views with unique commands, including the developer-only **Load sample organisation**; units are created, changed from a date, corrected and closed over HTTP with ProblemDetails codes (`duplicate_code`, `validation_failed`, `stale_revision` as 409); positions, locations, links and placements give a reporting line with names; facts and the snapshot are served; data survives a restart; and `POST /api/sample` loads the sample organisation once, with a second load adding nothing. Every command the manifest declares is wired in the page the views load.
`tests/Organisation/Organisation.Ui.Tests` (24 `node:test` tests, all passing): the Structure tree nests units with heads first and marks job shares, acting cover and vacancies; the Locations tree shows own and inherited calendars and flags retired ones; reporting-line steps read as sentences; the view model loads everything as at a date, ignores a slower earlier load, opens units and reporting lines, creates records from the as-at date, changes from a date with the revision, corrects the version in force, closes with a last day, explains stale revisions, keeps rejected editors open with the server message, defaults new placements, and runs every declared command including the developer sample; the service calls the agreed routes and turns problems into coded errors; the renderer escapes text and shows markers, steps, needs-attention flags and editor errors.
Packaging (2026-12-09): `scripts/Prepare-OrganisationScenario.ps1` published, containerised and exported the release; the image was run and served `/health`, the sample and the views with the bundled SDK. `scripts/Test-OrganisationQa.ps1` reran all four suites from clean builds and passed.
A live smoke test drove the real view model against a running host with the sample: the tree, locations, the Data Analyst's explicit line to the CDO, correction, creation and change all round-tripped.
Event delivery, increment 5 (2026-12-09):
- The Calendar replica is fed by Calendar's snapshot and events, and the sample no longer creates calendars.
- Organisation publishes through the shared outbox and declares its events in a version 2 manifest.
- See the [event-delivery verification](event-delivery.md#verification) for the tests.
- ~~AC-1's calendar replica and AC-9 are verified per component, but not yet end to end with Calendar in containers.~~ Verified end to end with real containers in increment 6.

Not yet verified:
- install and use inside the shell in Chrome (manual check pending; no browser suite yet);
- AC-10 ~~and AC-11~~.

People slice 2 (2026-12-12): Organisation follows People's `person.*` events and paged snapshot. AC-8 (departure ends placements) and AC-11 (People stopped) are verified end to end, with the [People widget verification](people-widget.md#verification) listing the tests.

AC-4e (2026-12-26): five UI tests, seen failing first, cover the paths, a parent not open on the date, the unit view, the choices and the unit's location names.
`Organisation.Ui.Tests` passes 37 of 37; the domain, infrastructure and HTTP suites pass 118, 9 and 36.
Installed in the Default scenario the same day, with the owner's data put back unchanged; not yet looked at in the shell.

## Usage guide

[Organisation Usage](../vault/Organisation%20Usage.md): starting the scenario, the sample organisation, the four views, change/correct/close, the API, checks and slice 1 limitations.
