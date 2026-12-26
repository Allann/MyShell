---
status: in-progress
status_date: 2026-12-26
---
# Leave Usage

The [Leave widget](../features/leave-widget.md) owns leave: leave types, balances kept as ledgers, accrual, requests and approvals.
It refers to people, units and calendars by id and keeps its own copies of what it needs, so it keeps working when People, Organisation or Calendar is stopped (see [[HR Shared Data]] and the [[Project Goal]]).

This guide covers slice 1, Leave standalone, slice 2a, following People and Organisation (2026-12-25), and slice 2b, following Calendar (2026-12-26).
The domain, storage, API and views pass their automated tests (2026-12-19).
In the [[Default Scenario Usage|Default scenario]] the runtime installs it and its sample loads through the shell's ingress (2026-12-19).
Not yet checked: use inside the shell in Chrome.

## Run it

On its own, from the repository root:

```powershell
$env:LEAVE_DATA_PATH = "$PWD/artifacts/leave-dev.db"
$env:LEAVE_ADMINISTRATOR_SUBJECT = "administrator"
$env:MYSHELL_STANDALONE = "true"
dotnet run --project src/Leave/Leave
```

Then open `/views/my-leave`.
The shell commands, including the developer-only sample command, aren't available there: load the sample with `POST /api/sample`.

In the shell: choose **Default scenario** in VS Code and press F5 (see [[Default Scenario Usage]]).
`scripts/Prepare-LeaveScenario.ps1` also prepares the first shell scenario plus `releases/leave` on its own.
The container listens on 8093, keeps its data in `/data/leave.db`, and sets `LEAVE_ADMINISTRATOR_SUBJECT=administrator`.

Settings:
- `LEAVE_DATA_PATH`: the SQLite database.
  To read it, see [[Widget Data Inspection]].
- `LEAVE_ADMINISTRATOR_SUBJECT`: the installing administrator's login subject.

## Where its people come from

Once People and Organisation are installed, Leave follows them; you load no sample and enter no people in Leave.
- **From People:** who there is, their name and employment, and which login is whose.
- **From Organisation:** units, placements (which set FTE), managers, `HR` designations and work calendars.
- **From Calendar** (2026-12-26): working weekdays and holidays, for this year and the next two.
- **Either order:** Leave starts from the other widget's snapshot, then follows its events.
- **Stopped:** Leave works from its copies while People, Organisation or Calendar is stopped, and catches up afterwards.

What that means for a person:
- **They need a placement to earn leave.**
  Someone in People with no substantive placement in Organisation is listed in Administration but accrues nothing.
- **Counting starts the day Leave first learns of them**, or on their start date if that is later.
  HR enters what they had on that day as the **opening balance**: hours only, because the date is fixed.
  A payroll figure from a later date goes in with **Adjust balance** and a reason.
- **Leaving** cancels leave after the last day.
- **Re-hire** keeps the balance and history and earns nothing for the gap.
  HR clears hours that were paid out with **Adjust balance**.
- **Deletion in People** hides the person and stops accrual.
  Pending leave, and approved leave that hasn't finished, is cancelled and the hours returned; past leave stays under their name.
- ~~**Leave can't be requested yet**, because Calendar doesn't publish working days.~~
  Developed 2026-12-26.
- **They need a work calendar to request leave**: that of the location of their primary placement, or of the nearest location above it that has one.

### When New request is disabled

**New request** is disabled, with the reason beside it, when Leave couldn't count any day whatever dates you chose:

| Reason shown | What to do |
| --- | --- |
| No work calendar applies to you | In Organisation, give the person a primary placement at a location, and choose a calendar for that location or one above it. |
| Your calendar has been retired or no longer exists | In Organisation, the location shows **Needs attention: calendar retired**; edit it and choose a new calendar. This happens after Calendar is reset. |
| Leave is waiting for working days from Calendar | Start Calendar and wait a few seconds. If it stays, see "Working days for other widgets" in [[Calendar Usage]]. |

Press **Refresh** once it is fixed.
The shell's **New request** command shows the same reason instead of opening the form.
A problem with particular dates, such as only holidays or a year Calendar hasn't published, shows in the form.

## Who you are

In the shell, the runtime tells Leave who is signed in (see [[Authentication Usage]]).
On a personal PC that is always the local owner, `administrator`, who is also the installing administrator.
Run on its own with `MYSHELL_STANDALONE=true`, Leave believes the `X-MyShell-Subject` header, and without it the viewer is the installing administrator.
**Anyone can then claim any subject**, so never do that with real HR data.

`GET /api/me` shows your subject, your linked person (or `null`) and whether you are an HR administrator.
HR administrators are the people holding the `HR` designation.
~~While nobody holds it,~~ Until one of them has a linked login (changed 2026-12-24), the installing administrator is one (bootstrap mode).
On a personal PC the local owner always is, because nobody else can sign in.

A login with no linked person sees "Your login isn't linked to a person" on My leave, not an error.
Open People once so that HR sees you have signed in; when HR links your login there, Leave follows (see [[Authentication Usage]]).

~~In the shell on a personal PC you can therefore administer leave, but you have no leave of your own.~~
To see your own leave in the shell on a personal PC (2026-12-25), link your person in People to the login `administrator`, and place them in Organisation.
If the link arrives before the person's details, My leave says it hasn't received them from People yet.
To see what someone else sees, run Leave on its own and call the API with their subject, for example:

```powershell
curl.exe -H "X-MyShell-Subject: liam.obrien" http://localhost:5000/api/my-leave
```

## Load the sample leave (developer tools)

Use **Load sample leave** in My leave's developer tools in the shell, or send `POST /api/sample`.
Loading again adds and changes nothing.

Once Leave follows People or Organisation (2026-12-25), the sample adds only opening balances and requests, for the sample people Leave knows, and says how many people it skipped.
Load the samples in this order: Calendar, People, Organisation, then Leave.
~~The sample requests return with the Calendar part.~~
Since 2026-12-26 it also adds the requests listed below, for people whose working days Leave has.
A request Leave would refuse, for example because Olivia Hart has no calendar, is left out.

~~Until slice 2 connects Leave to the broker,~~ When Leave runs without People and Organisation, the sample also seeds Leave's copies of People, Organisation and Calendar:
- **Organisation's 25 sample people**, with the same ids and logins such as `liam.obrien` and `grace.okafor`, their units and reporting lines.
  Once Leave follows People, the logins come from People instead, so load People's sample too.
- **HR:** Grace Okafor, Daniel Kim and Sofia Rossi.
- **Job share:** Hannah Scott and Ravi Patel, 0.5 FTE each, both manage Jack Wilson and Zara Ahmed.
- **Acting cover:** Tom Fischer acts as Delivery Manager from two weeks ago to 60 days ahead, while Noah Taylor is away, so the Support officers' requests go to him.
- **No calendar:** the Paris staff (Claire Dubois, Julien Moreau, Amelie Laurent) can't request leave until Organisation gives them a work calendar.
- **Contractor, then employee:** Kai Nguyen earns nothing for the contractor period.
- **Calendar:** Australian holidays for 2026 to 2028, as Calendar calculates them.
- **Balances:** opening balances on 1 January of the current year, then accrual for every ended month.
- **Requests:**
  - Jack Wilson: pending, for Hannah or Ravi.
  - Zara Ahmed: approved by Hannah.
  - Mei Chen: declined by Liam O'Brien, with a reason.
  - Oliver Green: cancelled.
  - Olivia Hart: pending; she has no manager, so it goes to HR.
  - Mia Robinson: a part day of 3.5 hours.

## Rules worth knowing

- **Leave types:** annual leave (152 hours a year at 1.0 FTE) and personal/carer's leave (76 hours).
  Only people employed as employees can request them.
- **Accrual:** daily, by FTE (the sum of a person's substantive placements; acting placements don't count), posted as one ledger entry per ended month.
  Leave posts when it starts and every hour after; `POST /api/accrual` posts now.
  A change reaching into a posted month adds a correcting entry; entries are never edited.
- **Balance:** always the sum of the ledger, stored to 4 decimal places and shown to 2.
  The projected balance adds accrual up to the day before a request starts and takes off pending requests.
- **Requests:** full days deduct the working days that are not holidays on the person's calendar, at their hours per working day (7.6 unless HR sets otherwise).
  A part day is one working day, in 0.25-hour steps, less than a full day.
  Overlapping requests, and requests that would take the balance below the type's limit (0 by default), are rejected.
- **Approval:** by the person's manager, or any one of several; nobody approves their own request.
  With no manager it goes to HR.
  The limit is checked again on approval, which posts the deduction dated the start.
- **Cancelling:** the requester cancels pending leave, or approved leave that hasn't started, which reverses the deduction.
  HR can cancel any open request.
- **Changes after the fact:** a holiday added after approval recalculates the deduction and adjusts the ledger; a departure cancels leave from the end date.

## Views

- **My leave:** balances, projected balances, the ledger for each type, and your requests.
  **New request** previews the deduction and the remaining balance as you type.
- **Approvals:** the requests you may approve, with the requester's projected balance.
  **Decline** needs a reason.
- **Who's away:** approved and pending leave for people placed in a unit, including acting placements, in a date range.
- **Administration** (HR only): edit leave types, choose a person to see their leave, record an opening balance (hours only), adjust a balance with a reason, set hours per working day, and cancel requests.

## API and events

The main routes:
- `GET /api/me`, `GET /api/my-leave`
- `POST /api/requests/preview`, `POST /api/requests`, and for one request `/approve`, `/decline` and `/cancel`
- `GET /api/approvals`, `GET /api/units`, `GET /api/whos-away?unit=&from=&to=`
- `GET /api/leave-types`, `PUT /api/leave-types/{code}`
- `GET /api/people`, and for one person `GET /leave`, `POST /opening-balances`, `POST /adjustments` and `PUT /hours-per-day`

Rejections are ProblemDetails with a `code`:
- `forbidden` (403)
- `not_found` (404)
- `stale_revision`, `request_not_open` and `opening_balance_exists` (409)
- `not_working_day`, `no_working_days`, `overlap`, `exceeds_limit`, `not_eligible` and similar (400)

Leave publishes `leave.requested`, `leave.approved`, `leave.declined`, `leave.cancelled` and `leave.balanceChanged` through its outbox, as described in `docs/events/leave.asyncapi.json`.
- `GET /api/facts?after=` lists the published facts.
- `GET /api/snapshot` is the bootstrap: every request and balance with the stream position.
- ~~Slice 1 consumes nothing.~~
  ~~Leave consumes People's `login.linked` and `login.unlinked` since 2026-12-24.~~
  Since 2026-12-25 Leave consumes People's `person.*` and `login.*`, and Organisation's units, positions, placements, reporting lines, work calendars and designations.
  Since 2026-12-26 it also consumes Calendar's `calendar.*`.

## Test it

```powershell
powershell.exe -NoProfile -ExecutionPolicy Bypass -File scripts/Test-LeaveQa.ps1
```

This runs the domain, infrastructure, HTTP and UI suites from clean builds.
Add `-Package` to also publish, containerise and export the release.

## Limitations

- ~~Only the local owner can sign in until Keycloak sign-in exists (see "Who you are").~~
  People can sign in to a shared installation since 2026-12-24, but nobody's login is linked to a person yet (authentication slice 3).
- ~~**Typing in a text field comes out backwards** ("Payroll" becomes "lloryaP"), found 2026-12-24 and not fixed yet.~~
  Fixed 2026-12-24.
- ~~People, Organisation and Calendar data come from the sample and tests, not events (slice 2).~~
  ~~Only login links come live, from People (2026-12-24).~~
  People and Organisation arrive live since 2026-12-25, and Calendar's working days since 2026-12-26.
- People publishes only the current employment period, so a correction HR makes to an earlier period doesn't reach Leave.
- If Organisation is reinstalled and starts empty, Leave can still show units and placements from before (see [[Default Scenario Usage]]).
- No Balances or Who's away panels in People and Organisation, and no shell context or intents (later).
- No long service leave, casual employees or per-occasion leave types.

[[Usage Index]] · [[HR Widget Catalogue]] · [[People Usage]] · [[Organisation Usage]]
