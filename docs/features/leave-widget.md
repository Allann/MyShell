# Leave widget

Status: Agreed, 2026-12-19; slice 2a (People and Organisation) developed 2026-12-25, its automated and end-to-end checks pass, check in Chrome pending; the Calendar part (slice 2b) agreed and developed 2026-12-26, its automated checks pass and it runs in the Default scenario with its earlier data kept, check in Chrome pending; slice 1 developed 2026-12-19, its automated checks pass; runs in the Default scenario; check in Chrome inside the shell pending.
~~Agreed, 2026-12-19; slice 1 in progress.~~
~~Draft proposal, 2026-12-07; not agreed.~~
The owner confirmed shared understanding of slice 1 ("yes, confirmed") on 2026-12-19, after ten questions, each answered "yes, as recommended".
The proposed acceptance criteria, edge cases and dependency table below are agreed as drafted, with the dated decisions recorded alongside them.

## Delivery slices

Decided 2026-12-19 ("yes, as recommended"):
- **Slice 1, Leave standalone**, built like [Organisation's slice 1](organisation-widget.md) and [People's slice 1](people-widget.md): widget-owned storage, an outbox with published events, headless capabilities and views.
  Its People, Organisation and Calendar replicas are fed by test fakes and sample data.
  It covers leave types, work arrangements, FTE-pro-rated accrual, the balance ledger, full and part-day requests with holiday exclusion, approval and fallback approvers, the request state machine, the edge cases, "my leave", the manager's queue and "who's away".
  Targets AC-2 to AC-9.
  Slice 1 views and sample, decided 2026-12-19 ("yes, as recommended"), each view with Refresh and New commands:
  1. **My leave**: balances and projected balances per type, ledger entries and own requests; **New request** shows the projected balance and deduction before submitting; the requester may cancel their pending requests and approved leave that has not started.
  2. **Approvals**: requests where the viewer is an approver (including job-share and fallback); HR administrators also see requests with no manager; Approve, or Decline with a required reason.
  3. **Who's away**: a unit and date range, listing the unit's people (from replicated placements) with approved and pending leave, marked as such.
  4. **Leave administration** (HR administrator only): leave types (rate, negative limit, active) with revision checks, work arrangements, opening balances and adjustments with a reason, any person's leave, and cancelling any request.
     A developer-only **Load sample leave** command, adding nothing when rerun, uses Organisation's 25 sample people with the same person ids.
     It seeds the placement, reporting-line, `HR` designation, work-calendar and identity-link replicas to match the People and Organisation samples.
     It seeds the calendar replica with working days and holidays for 2026–2028, recorded from Calendar's Australian sample rules.
     It adds opening balances, a part-timer, a contractor, someone with no manager, a job-shared position, and pending, approved, declined and cancelled requests.
- **Slice 2, Leave over the broker**: Calendar publishes working days and holidays (~~it does not yet~~ since 2026-12-26; see the [Calendar amendment](calendar-widget.md)), and Leave consumes People, Organisation and Calendar live.
  Targets AC-1's cross-widget part and AC-11.
  The People and Organisation part (slice 2a) was confirmed by the owner on 2026-12-25 ("yes, confirmed") and developed the same day.
  The Calendar part (slice 2b) was discussed and confirmed on 2026-12-26:
  - Order, decided 2026-12-25: People and Organisation first; Calendar follows.
    Until then people appear and accrue, but can't request leave unless Leave already holds their calendar.
  - Years, decided 2026-12-26 ("yes"): Calendar publishes each calendar's working weekdays and holidays for the current year and the next two, adding a year each January.
    A request beyond those years is refused with a clear message.
  - Calendars Calendar no longer has, decided 2026-12-26 ("yes, flag it and let HR choose"): after Calendar is reset or reinstalled, Organisation compares its copy with Calendar's again.
    A location using a calendar that is gone is flagged as needing attention, and HR chooses the new one; unused ones disappear.
    Organisation never switches a location to another calendar by name.
  - New request, decided 2026-12-26 (raised by the owner): **New request** is disabled when Leave lacks the calendar data to complete any request for that person.
  - Agreed criteria for the Calendar part (slice 2b), confirmed by the owner 2026-12-26 ("yes, confirmed, write the specs and start building"):
    - **S2-11 Working days published.**
      Calendar publishes each unretired calendar's working weekdays and holidays, as `calendar.workingYearChanged`, for the current year and the next two; it adds a year each January and publishes a year again when it changes (see the [Calendar specification](calendar-widget.md)).
    - **S2-12 Leave's copy.**
      Leave keeps its own copy, so requests work while Calendar is stopped.
      A holiday change recalculates open requests (AC-8).
    - **S2-13 Calendar reset.**
      After Calendar is reset or reinstalled, Organisation compares its copy with Calendar's again: a location using a calendar that is gone is flagged as needing attention, and unused ones disappear.
      Leave treats a calendar Calendar doesn't have as retired.
    - **S2-14 New request.**
      **New request** is disabled, with the reason beside it, when no day from today onwards could be counted for the person: no calendar assigned, the calendar is retired or gone, or its working days have not arrived.
      The shell's **New request** command shows the same reason instead of opening the form.
      Refresh enables it once the data is there.
      The server still checks every save; a problem with particular dates still shows in the form.
    - **S2-15 Existing installations** catch up without a reset.
    - **S2-16 Sample requests** return once Leave has the sample people's calendars.
  - Agreed test boundaries for slice 2b: each widget's domain, HTTP/event and UI suites, `Widget.Events.Tests` against a real broker, and `EventDelivery.EndToEnd` with real containers.
  - Counting, decided 2026-12-25: Leave counts accrual from the day it first learns of a person, or their start date if that is later.
    HR enters an opening balance for anything earned before.
    ~~Without an opening balance, accrual starts at the first employee period's start.~~
    Superseded for people learned from People: it would invent years of leave without knowing what was taken, and People publishes only the current employment period.
  - Opening balance date, decided 2026-12-25: always the day Leave started counting for that person; ~~HR chooses the date~~ HR enters only the hours.
    This stops months Leave has already posted from being counted twice.
    A later payroll figure is entered with Adjust balance and a reason.
  - Re-hire, decided 2026-12-25: the person keeps their balance and history; HR clears paid-out hours with Adjust balance and a reason.
    They accrue nothing while away.
    Leave remembers earlier employment periods itself, because People publishes only the current one.
  - Deletion in People, decided 2026-12-25: Leave hides the person from its lists and stops their accrual.
    It cancels their pending leave and any approved leave that hasn't finished, returning the hours.
    Past leave and ledger entries stay, under their name.
  - Agreed criteria for the People and Organisation part (slice 2a), 2026-12-25:
    - **S2-1 People.**
      A person registered in People appears in Leave's Administration list without a sample or restart; name and employment changes follow.
    - **S2-2 Own leave.**
      Someone whose login is linked in People sees their own balances in My leave.
      A link to a person Leave doesn't know yet starts working when that person arrives.
    - **S2-3 Organisation.**
      Placements (FTE and unit), reporting lines, `HR` designations, work calendars and unit names follow Organisation: they set accrual, approvers, HR administrators and Who's away.
    - **S2-4 Counting.**
      Accrual starts on the day Leave learned of the person, or their start date if later.
      The opening balance takes only hours and is dated that day.
    - **S2-5 Departure and re-hire.**
      A departure cancels leave after the last day.
      A re-hire keeps the balance and history, earns nothing for the gap, and causes no corrections to earlier months.
    - **S2-6 Deletion** behaves as decided above.
    - **S2-7 No calendar yet.**
      Someone whose calendar Leave doesn't hold sees their balance; a request is refused with a clear message.
    - **S2-8 Samples.**
      Once fed by its sources, Leave's sample adds no people, placements, reporting lines, designations or calendars.
      It adds opening balances for sample people it knows, and reports what it skipped.
      Sample requests return with the Calendar part.
    - **S2-9 Existing installations.**
      A Leave database that already follows People's login links picks up everyone already in People and Organisation, without a reset.
    - **S2-10 Independence.**
      Leave works from its copies with People, then Organisation, stopped, and catches up when they return.
      Repeated or late events change nothing twice.
  - Agreed test boundaries: `Leave.Domain.Tests` for each rule; `Leave.Tests` for events and snapshots through the consumer with real SQLite; `Leave.Ui.Tests` for the opening balance form; `EventDelivery.EndToEnd` with the real broker for S2-1, S2-3, S2-9 and S2-10; a manual check in the Default scenario in Chrome.
- **Later platform features**: the Balances and Who's away contribution panels (AC-10), shell context and intents.
  Leave is not complete before then.

## Problem and outcome

Employees request leave, managers approve it, and everyone needs accurate balances and a view of who is away.
Leave is the first HR widget made by consuming others (People, Organisation and Calendar).
It proves composition and dependency loss on a real workflow, which advances the [Project Goal](../vault/Project%20Goal.md).

## Proposed scope

Included:
- Leave types: the Australian National Employment Standards (NES) set, decided by the owner on 2026-12-08.
  That set is annual, personal/carer's (including unpaid carer's), compassionate, family and domestic violence, community service, and unpaid parental leave.
  ~~Annual, personal/carer's, long service, unpaid, and configurable others.~~
  Superseded 2026-12-08.
  The NES types do not all accrue: annual and personal/carer's accrue with ordinary hours, while others are granted per occasion or per year.
  First slice, decided 2026-12-08: only the two accruing types, paid annual leave and paid personal/carer's leave.
  The per-occasion and yearly-allowance types (compassionate, unpaid carer's, family and domestic violence, community service, unpaid parental) come in a later slice.
  Each type sets its unit (hours), its accrual rate per year at 1.0 FTE, its accrual frequency, whether it needs approval, and how far the balance may go negative.
- FTE, decided 2026-12-19 ("yes, as recommended"): on each date, a person's FTE is the sum of the FTE shares of their substantive placements in the Organisation replica.
  Acting placements are ignored; no substantive placement means no accrual that day.
  Accrual rates are set at 1.0 FTE (for example annual leave at 152 hours a year, 4 weeks of 38 hours) and pro-rated by each day's FTE.
- Work arrangements, owned by Leave: hours per working day for a person, default 7.6, effective-dated and changed only by the HR administrator.
  They convert leave days into hours; they do not set FTE.
  The person's calendar comes from Organisation's `workCalendar` fact: the calendar of their primary placement's location.
  ~~A person's calendar owned by Leave.~~
  Superseded 2026-12-07 by the location-calendar decision in the [Organisation draft](organisation-widget.md).
- Balances as a ledger: opening balances, accruals, deductions for leave taken, and manual adjustments with a reason.
  A balance is the sum of its ledger entries.
  Accrual posting, decided 2026-12-19 ("yes, as recommended"): accrual is calculated daily (that day's FTE × annual rate ÷ days in the year) and posted as one entry per person, type and calendar month, after the month ends.
  Slice 1 offers only the monthly frequency; the setting stays on the type.
  Future accrual is projected, never posted: a request's projected balance includes expected accrual to its start date at the FTE known today.
  A change reaching into a posted month (FTE, start date) adds a correcting entry with a reason; posted entries are never edited.
  Hours are stored to 4 decimal places and shown to 2.
  An opening balance is one entry entered by the HR administrator, dated the day Leave starts tracking that person.
- Requests: full or part days.
  Part days, decided 2026-12-19 ("yes, as recommended"): a part-day request covers one working day and states hours greater than 0 and less than the person's hours per working day, in 0.25-hour steps.
  Multi-day requests are whole working days only.
  A part day on a holiday or non-working weekday is rejected, naming the holiday or saying "not a working day".
  Overlap is checked by date: any approved or pending leave on that date blocks a part day.
  The deduction is the working days in the range, excluding public and calendar holidays, times hours per day.
  The request shows the projected balance at its start date.
  Balance checks, decided 2026-12-19 ("yes, as recommended"): the projected balance is the posted balance, plus projected accrual to the start date, minus every approved and pending request of that type not yet deducted.
  Approval posts the deduction at once, dated the leave's start date; declining or cancelling an approved request reverses it with an offsetting entry.
  Both types default to a negative-balance limit of 0 hours, which the HR administrator may raise; the limit is checked at submission and again at approval.
- Approval: requested, then approved, declined or cancelled.
  The approver is the person's manager from Organisation; when a job-shared position gives several managers, any one of them may approve.
  When there is no manager, the request goes to the HR administrator role.
- Permissions, decided 2026-12-08: managers approve; only the HR administrator role adjusts balances and configures leave types.
- Viewer and roles, decided 2026-12-19 ("yes, as recommended"), following [People](people-widget.md#delivery-slices): the viewer is the login subject in the `X-MyShell-Subject` header, or the configured installing administrator without it.
  Subjects map to people through a replica of identity links, fed by sample data and test fakes in slice 1; how it is fed live is decided with the forwarded-identity platform feature.
  A login with no linked person sees "Your login isn't linked to a person".
  Managers come from the replicated reporting lines (including acting and job-shared managers); the HR administrator role is held by people with Organisation's `HR` designation.
  ~~Until anyone holds `HR`,~~ Until someone who holds `HR` has a linked login (changed 2026-12-24), the installing administrator acts as HR administrator (bootstrap mode, as in People).
  The local owner of a personal PC is always an HR administrator (decided 2026-12-24; see [Authentication](authentication.md)).
  Until forwarded identity exists anyone reaching Leave can claim any subject, so authorization must exist before a shared backend holds real leave data.
- Self-service through the user's own person context ("who am I"): my balances and my requests.
  A manager's queue.
  A team "who's away" view for a unit.

Excluded:
- Award or agreement interpretation (Pay Rules).
- Leave payout on termination (payroll is out of scope).
- Medical certificates and other attachments (document management is out of scope).
- Email notifications and a shared Approvals inbox (later widgets).

## How shared context works for Leave

Follows [HR Shared Data](../vault/HR%20Shared%20Data.md).

- **Owns:** leave types, work arrangements, ledgers and requests.
- **Identifiers** ([Identifiers](../vault/Identifiers.md)): UUIDv7 entity ids for leave types and requests, never shown on screen.
  Business keys are leave type codes (such as `ANNUAL`) and request numbers (such as `LR-000123`).
  People, units and calendars are referenced only by their owners' entity ids.
- **Consumes:**
  - People: a replica of published profiles.
    It supplies names, status and the start date (accrual begins there), and departures.
    Login links arrive live since 2026-12-24 (see [Authentication](authentication.md)); the rest waits for slice 2.
  - Organisation: a replica of `reportingLine` facts (to choose approvers), `workCalendar` facts (which calendar applies to each person) and placements (for team views).
  - Calendar: working weekdays and holidays per calendar.
    The owner decided on 2026-12-07 that Calendar publishes events, and Leave keeps a replica of working days and holidays per calendar and year.
    ~~The fallback is a live call, with submission disabled while Calendar is unavailable.~~
- **Publishes:** `leave.requested`, `leave.approved`, `leave.declined`, `leave.cancelled` and `leave.balanceChanged`, for later Rostering, Timesheets or an external payroll system.
- **Context:** listens for `myshell.person` (shows that person's leave) and `myshell.orgUnit` (who's away).
  It broadcasts `myshell.leaveRequest`.
- **Intents handled:** `RequestLeave` (myshell.person) and `ViewLeave`.
- **Contributes:** a "Balances" panel on People's profile view and a "Who's away" panel on Organisation's unit view.

## Edge cases (proposed behaviour)

- A person's calendar is retired: existing requests keep the holidays already replicated, and new requests on that calendar are blocked until Organisation assigns another (see [Data Sharing](../vault/Data%20Sharing.md)).
- A request that overlaps the person's existing approved or pending leave is rejected.
- A holiday added after approval: the deduction is recalculated, the ledger is adjusted, and an event is published.
- The manager changes while a request is pending: the request moves to the new approver.
- A person departs with future approved leave: that leave is cancelled from the end date and the change is recorded in the ledger.
- A request that crosses an accrual date: the projected balance includes the accrual.
- A manager may not approve their own request.
  It goes to their manager, or to HR administrators.

## When a dependency stops

| Stopped | Leave behaviour |
| --- | --- |
| People | Works from the replica. New hires appear when People returns. |
| Organisation | Approvals use the last published manager. |
| Calendar | Works from the replica. Holiday changes arrive when Calendar returns. |
| Leave itself | People and Organisation are unaffected; only Leave's panels are disabled. |

## Proposed acceptance criteria

- AC-1: Leave is an independently packaged widget.
  It is tested headless with fake People, Organisation and Calendar inputs.
- AC-2: Configure leave types with revision checks.
  Inactive types cannot be requested.
- AC-3: Accrual is pro-rated by FTE from the employment start date and posted as ledger entries.
  A balance always equals the sum of its ledger.
- AC-4: For a calendar with Australian holidays, a request from Christmas Eve 2027 to 31 December 2027 deducts only the working days that are not holidays.
- AC-5: Part-day requests deduct the stated hours.
  A request that would exceed the type's negative-balance limit is rejected.
- AC-6: The approver is the manager in the replicated reporting line, or any one of several managers for a job-shared position.
  With no manager, or a self-approval, the request goes to the fallback.
- AC-7: State changes follow requested → approved, declined or cancelled only.
  Each change publishes its event once, through the outbox.
- AC-8: Each edge case above behaves as described.
- AC-9: "My leave" uses the current user's person context.
  A login with no linked person sees a clear message, not an error.
- AC-10: The Balances and Who's away panels appear in People and Organisation while the widgets they depend on are ready, and are disabled otherwise.
- AC-11: With People, then Organisation, stopped, requests and approvals still work from the replicas.
  With Calendar stopped, the behaviour matches the table above.

## Proposed test boundaries

Slice 1, decided 2026-12-19 ("yes, as recommended"), with code in `src/Leave/` and tests in `tests/Leave/`, written test-first:
- `Leave.Domain.Tests`: accrual tables (full-time, part-time, mid-month FTE changes, contractor periods, re-hire); deduction tables including AC-4 (24–31 December 2027) on recorded Calendar data; part days, balance and limit checks, overlaps; approver resolution (manager, job share, no manager, self-approval); the request state machine; each edge case driven through replica updates; the sample rules.
- `Leave.Infrastructure.Tests`: SQLite storage, the outbox (each event once), revision checks, and balance equal to the ledger sum.
- `Leave.Tests` (HTTP, in-process host): each capability with the viewer header, AC-9's unlinked-login message, HR-only actions refused for others, and payloads matching `docs/events/leave.asyncapi.json`.
- `Leave.Ui.Tests`: view-models for the four views.
- Manual: Leave in the Default scenario with the sample loaded, checked in Chrome and recorded under Verification.

Original proposal: Headless capability and event tests.
Table tests for the deduction and accrual calculations, using the real Calendar rules or recorded fixtures.
State-machine tests for requests.
Cross-widget tests for dependency loss.
View-model tests for my-leave, the approval queue and team views.

## Open questions

1. ~~Should Calendar publish holiday facts for Leave to replicate (recommended, following the agreed rule), or should Leave call Calendar live?~~
   Resolved 2026-12-07: Calendar publishes; Leave replicates.
2. ~~Is the work-arrangement link from a person to a calendar Leave's (recommended), or Organisation's through locations?~~
   Resolved 2026-12-07: Organisation's, through locations.
3. ~~Which leave types and accrual rules does the first slice need?~~
   Resolved 2026-12-08: the NES leave types.
4. ~~Who may approve, adjust balances and configure types?~~
   Resolved 2026-12-08: managers approve their team's requests; the HR administrator role adjusts balances and configures leave types.
   The wider role model is still shared with People.
5. ~~How should non-accruing NES types (per-occasion compassionate leave, a yearly family and domestic violence entitlement, unpaid parental leave) be modelled?~~
   Resolved 2026-12-08: deferred; the first slice has only annual and personal/carer's leave, which accrue.
6. ~~Are casual employees excluded from paid annual and personal/carer's leave, as the NES does?~~
   Resolved 2026-12-19 ("yes, as recommended"): people whose employment period is of type employee accrue both types; contractors never accrue and cannot request paid leave, seeing a clear "not eligible" message.
   People has no casual type yet, so casuals are deferred until it does.
   After a type change (a new employment period), accrual starts from that period's start date; earlier contractor periods earn nothing.
7. ~~Long service leave comes from state and territory law, not the NES: is it out of the first slice?~~
   Resolved 2026-12-19 ("yes, as recommended"): out of slice 1; a later slice adds it with state and territory rules chosen by the person's location, alongside the deferred per-occasion types.

## Verification

Slice 2b, 2026-12-26, Windows 11, .NET 10, written test-first.
The new domain, event, storage and UI tests were seen failing before the code was written.
Two were not: the check that Calendar's snapshot holds the published years, and the end-to-end test, which was written last and passed on its first run.

| Suite | Result |
| --- | --- |
| `Widget.Events.Tests` (real broker) | 28 of 28 |
| `Calendars.Domain.Tests`, `Calendars.Tests` | 118 of 118, 73 of 73 |
| `Calendars.Acceptance` | 136 of 139; the other three are browser scenarios that need `artifacts/calendar-qa-prepared`, which wasn't prepared |
| `Organisation.Domain.Tests`, `Organisation.Tests` | 119 of 119, 36 of 36 |
| `Leave.Domain.Tests`, `Leave.Tests`, `Leave.Infrastructure.Tests` | 136 of 136, 41 of 41, 6 of 6 |
| UI tests of Calendar, People, Leave and Organisation | 152 of 152 |

- S2-11: `WorkingYearTests`, `WorkingYearPublishingTests`.
- S2-12: `CalendarFeedTests`, `FeedTests`, and with Calendar stopped `WorkingDaysTests`.
- S2-13: `PublisherResetTests`, `CalendarReplicaTests`, `CalendarFeedTests`, and with Calendar reinstalled `WorkingDaysTests`.
- S2-14: `CalendarFeedTests`, `FeedTests.My_leave_says_why_no_leave_can_be_requested_until_it_can`, and the renderer and view-model tests.
- S2-15: `PublisherResetTests.A_consumer_from_before_origins_copies_its_source_once_more` and `WorkingYearPublishingTests.An_installation_from_before_working_years_publishes_them_when_it_starts`.
  Seen on the Default scenario 2026-12-26 with its earlier data restored: Calendar published 2026–2028, Leave copied them, and Organisation marked the calendar that no longer exists as retired and dropped the unused one.
- S2-16: `SampleTests`, `WorkingDaysTests`.
- `WorkingDaysTests` in `EventDelivery.EndToEnd` runs all four widgets in real containers with the real broker.

Slice 2a, 2026-12-25, Windows 11, .NET 10, written test-first.
`scripts/Test-LeaveQa.ps1` passed from clean builds: `Leave.Domain.Tests` 129, `Leave.Infrastructure.Tests` 6, `Leave.Tests` 39 and `Leave.Ui.Tests` 35, all passing.
Organisation's suites, whose snapshot now carries work calendars, also pass: 118, 9 and 36.
The other end-to-end tests (Calendar, People, Organisation and login links) pass too.
- S2-1, S2-3 and S2-10: `LeaveFeedTests.Leave_follows_People_and_Organisation_works_while_they_are_stopped_and_catches_up`, with real containers and the real broker.
- S2-2, S2-7 and S2-8: `FeedTests`, and the renderer and view-model tests.
- S2-4, S2-5 and S2-6: `PeopleFeedTests`, and for the opening balance's date `FeedTests` too.
- S2-9: `FeedTests`, and `LeaveFeedTests.An_installation_that_followed_only_login_links_picks_up_everyone_without_a_reset` end to end.
- 2026-12-25, in the Default scenario with the owner's own data, in headless Chrome: Leave, holding its earlier data, filled itself from People and Organisation (S2-9).
  Leave administration listed all 30 people who aren't deleted in People, with zero balances because counting started that day.
- Pending: the owner's own check in Chrome.

Slice 1, 2026-12-19, Windows 11, .NET 10, Node 24.18.0.
`scripts/Test-LeaveQa.ps1` passed from clean builds (evidence under `TestResults/2026-12-19/leave-qa/`):

| Suite | Result |
| --- | --- |
| `Leave.Domain.Tests` | 102 of 102 |
| `Leave.Infrastructure.Tests` | 6 of 6 |
| `Leave.Tests` (HTTP and AsyncAPI) | 13 of 13 |
| `Leave.Ui.Tests` (service, view model, renderer) | 27 of 27 |

`Runtime.Tests`' `EveryContainerfileCanCopyItsPublishedArtifacts` failed for Leave's Containerfile until `.containerignore` let `artifacts/leave/` in, then passed.

Criteria, slice 1:
- AC-1 (headless, fake inputs): the domain and HTTP suites run against builders and the sample, with no other widget.
  ~~Packaging is scripted (`Prepare-LeaveScenario.ps1`, and Leave joins the Default scenario) but not yet run.~~
  Packaged 2026-12-19: `Prepare-DefaultScenario.ps1` built and exported the image `localhost/myshell-leave-dev:1.0.0` (283 MB) and approved `leave-641052a5c992`, whose manifest declares the four views, port 8093, `/health` and `/widget.json`.
  The runtime, started from `debug.env` as the launch entry does, installed it and reported it ready alongside the other four widgets (2026-12-19).
  Through the shell's ingress: the page loaded; the sample loaded (stream position 61); Liam O'Brien saw his balances; Hannah Scott's queue held Jack Wilson's LR-000001; HR's held Olivia Hart's request with no manager; the administrator, unlinked once HR is held, saw "Your login isn't linked to a person".
- AC-2: `LeaveTypeTests` (revisions, HR only, invalid values), `RequestTests.An_inactive_leave_type_cannot_be_requested`, and the HTTP test `Only_hr_administrators_configure_types_and_balances`.
- AC-3: `AccrualTests` (FTE, part-time, mid-month changes, leap year, contractor periods, acting placements) and `LedgerTests` (monthly posting once, corrections, the balance equals the ledger sum); `StoreTests` checks the ledger survives storage.
- AC-4: `WorkingDayTests` and `RequestTests.A_full_day_request_deducts_its_working_days_that_are_not_holidays_times_hours_per_day`, on Calendar's own 2027 holidays: 24–31 December 2027 is 4 working days, 30.4 hours.
- AC-5: `RequestTests` (part days, limits with pending requests counted, raising the limit) and `ApprovalTests.The_limit_is_checked_again_at_approval`.
- AC-6: `ApprovalTests` (manager, job share, no manager goes to HR, no self-approval, manager changes while pending).
- AC-7: `ApprovalTests` (transitions, decided requests, stale revisions), `FactTests`, and `StoreTests.An_accepted_change_records_its_facts_once_and_in_order`; the AsyncAPI tests check the payloads.
- AC-8: each edge case has a domain test: retired calendar, overlap, holiday after approval, manager change, departure (`EdgeCaseTests`, `RequestTests`, `ApprovalTests`); crossing an accrual date (`The_projected_balance_includes_accrual_to_the_start_whether_or_not_months_are_posted`).
- AC-9: `AccessTests`, `ViewTests.A_login_with_no_linked_person_gets_a_clear_rejection_not_an_error`, the HTTP test `A_login_with_no_linked_person_sees_a_clear_message_not_an_error`, and the renderer test for the unlinked message.
- AC-10 and AC-11: later slices.

How it was built:
- Domain, infrastructure and UI tests were each seen failing for the behaviour before the code was written.
- Exception: the HTTP tests went from not compiling straight to passing, because the host was written in the same step; none was seen failing on behaviour.
  `/api/me`, added later, was.
- Smoke check, 2026-12-19: the host ran locally with the sample loaded; the page, scripts, styles and bundled SDK were served, and My leave, approvals, units, leave types, people and the request preview returned what the UI reads.

Pending:
- ~~The runtime installing the packaged image in the Default scenario, and~~ the manual check in Chrome inside the shell.
- `WhosAway` names a person missing from the People copy "(unknown to People)"; no test covers it.

## Usage guide

[Leave Usage](../vault/Leave%20Usage.md).
