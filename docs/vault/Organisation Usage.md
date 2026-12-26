---
status: in-progress
status_date: 2026-12-26
---
# Organisation Usage

The [Organisation widget](../features/organisation-widget.md) keeps an effective-dated structure: units, positions, locations, placements and reporting lines.
It adds a working HR foundation widget to the [[Project Goal]] and runs on its own.
You need neither People nor a Calendar release (see [[HR Widget Catalogue]]).
With a Calendar release installed, its calendars come from Calendar (see [Calendars from Calendar](#calendars-from-calendar)).

This guide covers slice 1.
The domain, storage, API and views pass their automated tests, and the packaged image has been run and probed.
Using it inside the shell in Chrome has not been checked yet.

## Start the scenario

Prerequisites are as in [[Shell Usage]].
In VS Code choose **Default scenario**, then press F5: Organisation is installed with Calendar and the other widgets (see [[Default Scenario Usage]]).
~~In VS Code choose **Organisation scenario**, then press F5.~~
That launch entry was removed on 2026-12-11.
To prepare Organisation on its own, from the repository root:

```powershell
powershell.exe -NoProfile -ExecutionPolicy Bypass -File scripts/Prepare-OrganisationScenario.ps1
```

This prepares the first shell scenario in `artifacts/organisation-scenario` and adds `releases/organisation`.
While the runtime runs, install the widget:

```powershell
Copy-Item -LiteralPath artifacts/organisation-scenario/releases/organisation -Destination artifacts/organisation-scenario/approved -Recurse
```

The widget listens on 8091 in its container.
Its data lives in `/data/organisation.db` (see [[Widget Data Inspection]] to read it).

To run it on its own, outside the shell:

```powershell
$env:ORGANISATION_DATA_PATH = "$PWD/artifacts/organisation-dev.db"
$env:MYSHELL_STANDALONE = "true"
dotnet run --project src/Organisation/Organisation
```

Then open `/views/structure`.
The shell commands aren't available there.

## Load the sample organisation (developer tools)

Open the Structure view, click **Developer tools** in the shell header, then **Load sample organisation**.
Without the shell, send `POST /api/sample`.

The sample loads Nova Holdings: 11 units, 5 locations, 25 positions and 25 people.
Every name ends in "(sample)".
Once Organisation has bootstrapped from People, the sample adds no people of its own.
It places only people People knows who are active on its baseline date, and its notice says how many placements it skipped.
In the Default scenario, load People's sample first.
It covers every agreed case:
- a job-shared head: Payroll Lead, Hannah Scott and Ravi Patel at 0.5 each;
- acting cover: Tom Fischer acts as Delivery Manager for Noah Taylor, from two weeks ago to 60 days ahead;
- a vacant head: Support Lead, so Support staff escalate to the Delivery Manager;
- an explicit "reports to": the Data Analyst in Platform reports to the Chief Data Officer in Paris;
- the **HR** designation on People & Culture;
- a future move: Platform moves under Technology on the first of next month.

The locations are Brisbane, with Tower One and Levels 10 and 11, and Paris.
The sample creates no calendars.
Brisbane gets Calendar's calendar named **Aussie** when Organisation already knows it and it isn't retired, and its floors inherit it.
Otherwise Brisbane has no calendar.
Paris never gets one.
~~Brisbane (calendar **Aussie (sample)**) and Paris (**France (sample)**).~~
Changed 2026-12-09 by [event delivery](../features/event-delivery.md).

Loading again adds only records whose codes are missing.
It never changes your edits.

## Who may change Organisation

Developed 2026-12-24.
Everyone signed in can read Organisation.
Only HR can change it: whoever fills a position in the unit designated `HR` and has a linked login (see [[Authentication Usage]]).
Until there is such a person, the installing administrator can.
On a personal PC, you always can.
Managers ask HR to change their team.
Everyone else sees no buttons that change anything, and the API answers 403 `forbidden`.
`GET /api/me` says whether you may (`canChange`).

## Views

Every view has an **As at** date, which is today by default, and a **Refresh** command.
Change the date to see the structure on any past or future day.

- **Structure**: the org chart as a tree of units.
  Each unit lists its positions with the head first.
  Markers show **Head**, **Job share**, **Acting**, **Covered by acting** and **Vacant**, plus any designation.
  Click a unit to open it.
  Click a person to see their reporting line.
- **Unit**: the unit's positions, placements and linked locations.
  From here you can change, correct or close the unit, its positions and placements.
  **Place someone** on a position starts a placement in it.
  **Link a location** and **End link** manage where the unit operates.
  Since 2026-12-26 a location shows its full path, as in "Brisbane › Tower One › Level 10", here and in every location choice.
  Choices also show the code and are sorted by path.
- **Locations**: the location tree with each location's calendar, marked *(inherited)* when it comes from an ancestor, plus its zone, address and units.
  **Needs attention: calendar retired** flags a location whose calendar is retired.
  A calendar Calendar has deactivated shows as "Name (inactive)".
  It flags nothing and can still be chosen.
  Retired calendars can't be newly chosen.
- **Reporting line**: choose a person to see their managers, the managing position and each step taken.
  For example: "Unit head: Support Lead (SUP-LEAD), vacant, so the line escalates".
  A person with no manager is told so.

## Change, correct and close

- **Change** (or **Change from a date**) applies from the date you give, which is the As at date by default.
  Fields you change carry forward through later versions; everything else keeps its own history.
- **Correct** fixes the version in force on the As at date in place.
  It doesn't create a new effective date.
- **Close** (**End** for placements and links) ends the record after the last day you give.
- Every save sends the record's revision.
  If someone else changed it first, the editor says so, and you refresh and try again.
- The server enforces the rules (AC-2 to AC-8 in the [agreement](../features/organisation-widget.md)).
  A rejected save keeps the editor open with the reason.
  For example, a unit can't close while it has open child units, positions or location links.

## API

All routes are under `/api` and accept `?asAt=yyyy-MM-dd` where a date applies.

| Resource | Routes |
| --- | --- |
| Units, positions, locations | `GET` list · `GET /{id}` history · `POST` create · `PUT /{id}` change · `PUT /{id}/versions/{from}` correct · `POST /{id}/close` |
| Placements | as above, but `POST /{id}/end` |
| Unit–location links | `GET /unit-locations` · `POST /unit-locations` · `POST /unit-locations/end` |
| People | `GET /people` · `GET /people/{id}/reporting-line` |
| Calendars | `GET /calendars`: id, name, `isActive`, `isRetired` |
| Publishing | `GET /snapshot` · `GET /facts?after=&limit=` |
| Developer | `POST /sample` |

`GET /health` answers `{"events": "connected"}` or `{"events": "disconnected"}`.

Errors are ProblemDetails with a snake_case `code`.
Conflicts such as `stale_revision` return 409, other rule breaches return 400, and an unknown record returns 404.

## Calendars from Calendar

Organisation's calendar list is a copy of Calendar's calendars: id, name, whether each is active or retired, and its version.
When the runtime gives Organisation broker settings, it does the following:
- On first start it asks the runtime for Calendar's snapshot and makes its copy exactly that.
  While Calendar isn't installed or ready it waits and asks again.
- A calendar a location still uses but that is missing from the snapshot is kept by name and marked retired.
- After Calendar is reset or reinstalled it takes the snapshot again (2026-12-26).
  Locations keep the old calendar, marked retired, until you choose another: Organisation never switches to one with the same name by itself.
- From then on it applies `calendar.created`, `calendar.changed` and `calendar.retired` once each, in order.
  It skips any event the snapshot already covered.
- It publishes its own facts (see the [agreement](../features/organisation-widget.md)) through the same broker.

Without broker settings it runs standalone and reports `events: disconnected`.
Calendars then come only from data already stored.

Each part is covered by automated tests, including end to end with real Calendar and Organisation containers.
See [[Events Usage]] for the scenario that installs both.
Using it inside the shell in Chrome is still a manual check.

## Checks

```powershell
powershell.exe -NoProfile -ExecutionPolicy Bypass -File scripts/Test-OrganisationQa.ps1 [-Package]
```

The script rebuilds and runs the domain, infrastructure and HTTP suites and the UI tests, saving evidence under `TestResults/<date>/organisation-qa`.
`-Package` also prepares the release and checks the bundled SDK.
Last run 2026-12-09: 95 domain, 6 infrastructure, 6 HTTP and 24 UI tests passed.

## People from People (People slice 2)

Organisation consumes People's `person.*` and, since 2026-12-24, `login.*` events and bootstraps from People's paged snapshot.
- **Names and dates** follow People's registrations, profile and employment changes.
- **Departure** ends the person's open placements on their last day, leaving the positions vacant.
  A re-hire updates the dates but doesn't restore ended placements.
- **Deletion** hides the person from the placement editor and rejects new placements for them.
  Existing placements stay, shown as "Name (deleted)"; nothing is ended.
- **People's snapshot is authoritative.**
  A person People doesn't list but a placement still names is kept by name, shown as "Name (unknown to People)" and hidden from the editor.
  Anyone else People doesn't list is dropped.
- **People stopped.**
  The org chart, the people list and placements for people Organisation knows keep working (AC-11).

`GET /api/people` returns each person's `standing`: `known`, `deleted` or `unknownToPeople`.
Organisation's snapshot also carries `reportingLines`, `designations` and (since 2026-12-25) `workCalendars`, every person's dated timeline shaped as the published facts.

## Limitations

- ~~**No event delivery.** Calendar and People don't publish to Organisation yet.~~
  Calendars now arrive from Calendar (above), verified end to end by automated tests.
  ~~**No People.** People come only from the sample. Real people can't be placed until the People widget exists. Organisation's facts are published to the broker, and served at `/api/facts`, but nothing consumes them yet.~~
  People now arrive from People, and People consumes Organisation's reporting lines and designations (see "People from People").
- ~~**Typing in a text field comes out backwards** ("Payroll" becomes "lloryaP"), found 2026-12-24 and not fixed yet.~~
  Fixed 2026-12-24.
- ~~**No editing rights.** Any signed-in user can edit. Authorization must exist before shared use with real HR data.~~
  Only HR can edit since 2026-12-24 (above).
- **Not yet checked in the shell.**
  Install, command and view use in Chrome inside the shell is a pending manual check, and there is no browser test suite.
- **Performance.**
  Reporting-loop checks and fact derivation scan every position and person on each boundary date.
  This suits sample-sized organisations; large structures have not been measured.

[[Usage Index]] · [[Ecosystem Map]]
