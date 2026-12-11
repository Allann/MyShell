---
status: in-progress
status_date: 2026-12-11
---
# People Usage

The [People widget](../features/people-widget.md) owns who a person is: their
record, employment periods and employee number. Other widgets refer to a person by
id and keep working when People is stopped (see [[HR Shared Data]] and the
[[Project Goal]]).

This guide covers slice 1, People standalone. The domain, storage, API and views
pass their automated tests. The packaged image runs in the [[Default Scenario Usage|Default scenario]],
where its sample has been loaded through the shell's ingress (2026-12-11). Not yet
checked: use inside the shell in Chrome.

## Run it

On its own, from the repository root:

```powershell
$env:PEOPLE_DATA_PATH = "$PWD/artifacts/people-dev.db"
$env:PEOPLE_ADMINISTRATOR_SUBJECT = "administrator"
dotnet run --project src/People/People
```

Then open `/views/directory`. The shell commands aren't available there.

In the shell: choose **Default scenario** in VS Code and press F5 (see
[[Default Scenario Usage]]). `scripts/Prepare-PeopleScenario.ps1` also prepares the first
shell scenario plus `releases/people` on its own, as for [[Organisation Usage]]. The container
listens on 8092, keeps its data in `/data/people.db`, and sets
`PEOPLE_ADMINISTRATOR_SUBJECT=administrator`.

Settings:
- `PEOPLE_DATA_PATH`: the SQLite database.
- `PEOPLE_ADMINISTRATOR_SUBJECT`: the installing administrator's login subject.
- `PEOPLE_EMPLOYEE_NUMBER_PREFIX` and `PEOPLE_EMPLOYEE_NUMBER_DIGITS`: the employee
  number format. The default is `E` and 6 digits, as in `E000123`.

## Who you are

The shell does not forward a login identity yet. Until it does:
- People reads the viewer's login subject from the `X-MyShell-Subject` request header.
- Without the header, the viewer is the installing administrator.
- **Anyone who can reach the widget can claim any subject.** Don't use it with real
  HR data on a shared backend.

`GET /api/me` shows who you are: your subject, your linked person (or `null`),
whether you have HR rights, and whether you are in bootstrap mode.

**Bootstrap mode:** while nobody holds the `HR` designation, the administrator has
HR rights, so a fresh installation is usable at once. As soon as anyone holds `HR`,
the administrator loses them. They return if the HR unit empties.

In the browser you are always the administrator, because a browser sends no header.
So after the sample loads, the views show everyone by name and employee number only.
To see what someone else sees, call the API with their subject, for example:

```powershell
curl.exe -H "X-MyShell-Subject: grace.okafor" "http://localhost:5000/api/people?text=Jack"
```

## Load the sample people (developer tools)

Use **Load sample people** in the Directory view's developer tools, or send
`POST /api/sample`. Loading again adds and changes nothing.

What the sample contains:
- **Organisation's 25 sample people**, with the same ids, each linked to a login such
  as `grace.okafor` or `liam.obrien`.
- **Special cases:**
  - Ben Carter: departed.
  - Rosa Diaz: re-hired after a gap.
  - Kai Nguyen: contractor, then employee.
  - Leo Park: starts in three weeks.
  - Pat Error: deleted.
- **Two pending requests:** Nina Novak, and Ben Carter returning, which the duplicate
  warning finds.

It also seeds People's copy of Organisation's facts to match Organisation's sample.
Slice 2 replaces this copy with Organisation's events.
- **HR:** Grace Okafor, Daniel Kim and Sofia Rossi (People & Culture) hold HR.
- **Job share:** Hannah Scott and Ravi Patel both manage Jack Wilson and Zara Ahmed.
- **Acting cover:** Tom Fischer manages the Support officers from two weeks ago to
  60 days ahead, while Noah Taylor is on leave.
- **Future restructure:** Chloe Martin reports to Claire Dubois from the first of
  next month.

## Who sees what

| Viewer | Sees |
| --- | --- |
| The person | Everything |
| Their manager, including acting managers and job-sharers, for their dates | Work profile and emergency contacts |
| HR | Everything, and the request queue |
| Everyone else | Name and employee number |

The status filter only matches people whose status you may see.

## Views

- **Directory:** search by name or employee number, filter by status, 25 per page.
  - **New person** (HR only) creates a person.
  - **New request** asks HR for a new person.
- **Profile:** the sections you may see. HR also gets:
  - **Edit**
  - **Record end date**: the person is departed from the next day; clear the date to
    undo.
  - **Re-hire**: a new period on the same person, keeping their employee number.
  - **Change employee number**: it can't be one anyone has held.
  - **Link login**
  - **Delete**: hidden from searches; references still show the name.
- **Requests:**
  - HR reviews pending requests. **Review** shows likely duplicates, and HR can then
    create a new person or re-hire a departed one, correcting values first if needed.
  - HR can **Decline** with a reason.
  - Requesters see their own requests and can **Withdraw** pending ones.

## API and events

The main routes:
- `GET /api/people`, `GET /api/people/{id}` and `GET /api/people/{id}/name`
- `POST /api/people`, and for an existing person `PUT` on itself, `/periods/{start}`,
  `/employee-number` and `/login`, plus `POST` on `/rehire` and `/delete`
- `GET /api/me`
- `/api/requests` and, for one request, `/duplicates`, `/approve`, `/decline` and
  `/withdraw`

Rejections are ProblemDetails with a `code`:
- `forbidden` (403)
- `not_found` (404)
- `stale_revision` and `request_not_pending` (409)
- `validation_failed`, `duplicate_work_email` and similar (400)

People publishes `person.registered`, `person.profileChanged`,
`person.employmentChanged`, `person.departed` and `person.deleted` through its
outbox, as described in `docs/events/people.asyncapi.json`.
- `GET /api/facts?after=` lists the published facts.
- `GET /api/snapshot?page=&size=` is the paged bootstrap.
- Health reports `events: disconnected` without a broker.

## Checks

```powershell
powershell.exe -NoProfile -ExecutionPolicy Bypass -File scripts/Test-PeopleQa.ps1
```

This runs the domain, infrastructure, HTTP and UI suites from clean builds.

## Limitations (slice 1)

- No forwarded identity (see "Who you are").
- Organisation's facts come from the sample and tests, not events (slice 2).
- No `myshell.person` context, intents or profile panels from other widgets.
- No self-service editing and no erasure.

[[Usage Index]] · [[HR Widget Catalogue]] · [[Organisation Usage]]
