---
status: in-progress
status_date: 2026-12-26
---
# Calendar Usage

[[Calendar Widget]] adds standalone calendars and holiday knowledge to the
[[Project Goal]]. No organisation or site assignment is needed.

## Start the scenario

Use the prerequisites in [[Shell Usage]]: .NET 10.0.404, Node, Chrome, Podman's
running `myshell-spike` connection and the existing trusted development certificate.
In VS Code choose **Default scenario**, then F5: Calendar is installed with the other
widgets (see [[Default Scenario Usage]]). ~~In VS Code select **Calendar and calculator scenario**, then F5.~~
That launch entry was removed on 2026-12-11. The Calendar-only preparation still works; it
builds the shell/runtime and publishes, packages and exports both widgets:

```powershell
pwsh -NoProfile -File scripts/Prepare-CalendarScenario.ps1
```

While F5 runs, install either or both prepared releases:

```powershell
Copy-Item -LiteralPath artifacts/calendar-scenario/releases/calculator -Destination artifacts/calendar-scenario/approved -Recurse
Copy-Item -LiteralPath artifacts/calendar-scenario/releases/calendars -Destination artifacts/calendar-scenario/approved -Recurse
```

Expect four Calendar entries and Calculator. The preparation path and real HTTPS
install/use/restart/remove lifecycle pass automated checks; pressing F5 in VS Code
itself has not been automated. Aspire/direct-process widget debugging stays deferred.

## Load Australian sample data (developer tools)

Developed 2026-12-06. With the Calendars view open, click **Developer tools** in the
shell header. A **Load Australian holidays** button appears beside the view's other
commands (it is hidden whenever developer tools are closed). It adds:
- jurisdiction **Australia** (code AU, no time zone) and its eight states and
  territories, each with Australia as parent and its own time zone;
- about 20 holiday definitions as rules: national holidays plus each state's own,
  with their local names (for example Eight Hours Day in Tasmania, May Day in the NT);
- calendar **Aussie**: Australia, Australia/Sydney, Monday–Friday 9–17.

Clicking it again adds only what is missing and never changes your edits. Open
**Aussie** and view a month or the range 1 Dec 2026 – 30 Dec 2027: state holidays are
labelled with their states (for example "Labour Day — QLD") and don't make the day
a non-working day for the national calendar. Weekend holidays show their additional
weekday ("additional day for 2027-12-25"); in 2027 Boxing Day's is Tuesday 28
December, because Monday is Christmas's. The ACT's Anzac Day works the other way
round: in 2027 Monday 26 April shows "Anzac Day — ACT" and Sunday 25 April shows
"Additional public holiday for Anzac Day — ACT"; both are holidays. For every state and territory these dates
match the Fair Work Ombudsman's published 2026–27 lists, except for holidays that
are part-day, regional, set each year (Victoria's AFL Grand Final Friday) or for
Tasmania's public service only (Easter Tuesday), which aren't loaded.

## Who may change Calendar

Developed 2026-12-24. Everyone signed in can read Calendar, preview rules and generate holidays.
Only platform administrators can change it, and on a personal PC you are one (see [[Authentication Usage]]).
Everyone else sees no New, Edit, Retire or Delete buttons, and the API answers 403 `forbidden`.
`GET /api/me` says whether you may (`canChange`).

## Manage and calculate

- **Jurisdictions** → **New jurisdiction**: enter Name, Code, Type and time zone.
  Use Parent jurisdiction to build a hierarchy.
- **Calendars** → **New calendar**: choose a Primary jurisdiction, time zone,
  working weekdays and start/end hours. **View** opens month/year/date-range views.
- **Holiday definitions** → **New definition**: select fixed date, nth/last weekday,
  Easter offset, Chinese/Islamic/Hebrew lunar, or custom calculation. Add jurisdiction
  observation rules with substitutions, effective dates and local names.
- **Preview** accepts comma-separated Gregorian years and shows calculated and
  observed dates. **Generate holidays** queries jurisdiction/year knowledge; it
  does not save generated calendar holidays.
- **Calendar holidays** holds calendar-specific one-off or annual dates.

Example verified against the real C# backend in Chrome: create jurisdiction `TEST`
and a December 25 definition with Monday substitution and an observation rule for
TEST. Generate 2027: calculated December 25, observed December 27. Create `Workshop`
with Monday–Friday and 08:00–17:00. Add an annual December 24 closure dated 2026;
the 2027 month/year/date-range views show it on December 24. Chinese month 1/day 1
previews return February 17 in 2026 and February 6 in 2027.

Failed stale edits retain inputs and show an error. Cancel and reload the current
record before reconciling another editor's change. Filters and unsaved editor
state belong to each presentation.

## Retire a calendar

Other widgets keep copies of calendars (see [[Events and Commands]]), so a calendar
is retired, never deleted. Jurisdictions, holiday definitions and calendar holidays
are still deleted once nothing references them.

- **Calendars** → **Retire** on a row asks for confirmation. Retirement is final: the
  calendar keeps its holidays and date queries, but it can no longer be edited or
  retired again, and it publishes `calendar.retired`.
- Retired calendars are hidden from the list. Tick **Show retired** to list them with
  the status **Retired**. They have no Edit or Retire action.
- A stale revision or an already retired calendar keeps the dialog open with the
  problem.
- Over HTTP: `POST /api/calendars/{id}/retire` with `{"version": n}`. `DELETE` on a
  calendar answers 405 `retire_instead`. `GET /api/calendars?includeRetired=true`
  lists retired calendars, and `GET /api/snapshot` returns every calendar with
  Calendar's event position.

Verified 2026-12-09 by the HTTP, acceptance and view-model tests. Not yet checked in
a browser.

## Working days for other widgets

Developed 2026-12-26.
Calendar publishes each calendar's working weekdays and holidays for this year and the next two, so [[Leave Usage|Leave]] can count leave while Calendar is stopped.
- There is nothing to press: saving a calendar, a holiday or a rule publishes the years it changes, and each January adds a year.
- Retired calendars are no longer published; inactive ones are.
- State holidays, and holidays of type Optional, don't count as days off.
- If a holiday rule can't be calculated for a year, that year isn't published.
  **Generate holidays** for that year shows the reason.
- After you reset or reinstall Calendar, its calendars are new ones, even with the same name.
  Locations that used the old ones show **Needs attention** in [[Organisation Usage|Organisation]], where HR chooses the new calendar.

## Storage and removal

Calendar owns its SQLite database, selected by `CALENDARS_DATA_PATH`; the image
uses `/data/calendars.db` in an anonymous container volume. Stopping/starting the
same container preserves saved data (verified). This does not promise data
reattachment after uninstall/reinstall. Page drafts are transient. To read the
database, see [[Widget Data Inspection]].

To remove Calendar normally, remove only its approved release directory. Keep the
shell running until developer tools report cleanup, then stop debugging:

```powershell
Remove-Item -LiteralPath artifacts/calendar-scenario/approved/calendars -Recurse
```

The active removed view returns home; Calculator keeps working. Rebuilding prepares
a release outside the approved folder. Remove the previous release before copying
an updated one, as in [[Shell Usage]].

## Calculation profiles

Dates are date-only values. Calendar time zones are metadata, not browser date
conversions. Lunar calculations use .NET ChineseLunisolarCalendar,
zero-adjustment HijriCalendar and HebrewCalendar; a Gregorian year can contain
two Hijri occurrences. Unsupported dates produce explicit errors. Annual February
29 holidays have no non-leap-year occurrence.

Custom rule JSON retains the reference vocabulary, for example:

```json
{"ruleType":"Composite","compositeOperation":"AVERAGE","subRules":[{"name":"first","formula":"1/1 + 1"},{"name":"second","formula":"1/1 + 3"}]}
```

The result for 2026 is January 3. Supported forms and remaining acceptance evidence
are tracked in the [feature specification](../features/calendar-widget.md).

[[Usage Index]] · [[Shell Usage]] · [[Widget SDK]]
