# Leave widget

Status: Draft proposal, 2026-12-07.
Not agreed.
Discovery questions remain open, and nothing here authorizes implementation.

## Problem and outcome

Employees request leave, managers approve it, and everyone needs accurate balances and a view of who is away.
Leave is the first HR widget made by consuming others (People, Organisation and Calendar).
It proves composition and dependency loss on a real workflow, which advances the [Project Goal](../vault/Project%20Goal.md).

## Proposed scope

Included:
- Leave types: the Australian National Employment Standards (NES) set, decided by the owner on 2026-12-08.
  That set is annual, personal/carer's (including unpaid carer's), compassionate, family and domestic violence, community service, and unpaid parental leave.
  ~~Annual, personal/carer's, long service, unpaid, and configurable others.~~ Superseded 2026-12-08.
  The NES types do not all accrue: annual and personal/carer's accrue with ordinary hours, while others are granted per occasion or per year.
  First slice, decided 2026-12-08: only the two accruing types, paid annual leave and paid personal/carer's leave.
  The per-occasion and yearly-allowance types (compassionate, unpaid carer's, family and domestic violence, community service, unpaid parental) come in a later slice.
  Each type sets its unit (hours), its accrual rate per year at 1.0 FTE, its accrual frequency, whether it needs approval, and how far the balance may go negative.
- Work arrangements, owned by Leave: hours per working day for a person.
  The person's calendar comes from Organisation's `workCalendar` fact: the calendar of their primary placement's location.
  ~~A person's calendar owned by Leave.~~ Superseded 2026-12-07 by the location-calendar decision in the [Organisation draft](organisation-widget.md).
- Balances as a ledger: opening balances, accruals, deductions for leave taken, and manual adjustments with a reason.
  A balance is the sum of its ledger entries.
- Requests: full or part days.
  The deduction is the working days in the range, excluding public and calendar holidays, times hours per day.
  The request shows the projected balance at its start date.
- Approval: requested, then approved, declined or cancelled.
  The approver is the person's manager from Organisation; when a job-shared position gives several managers, any one of them may approve.
  When there is no manager, the request goes to the HR administrator role.
- Permissions, decided 2026-12-08: managers approve; only the HR administrator role adjusts balances and configures leave types.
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

Headless capability and event tests.
Table tests for the deduction and accrual calculations, using the real Calendar rules or recorded fixtures.
State-machine tests for requests.
Cross-widget tests for dependency loss.
View-model tests for my-leave, the approval queue and team views.

## Open questions

1. ~~Should Calendar publish holiday facts for Leave to replicate (recommended, following the agreed rule), or should Leave call Calendar live?~~ Resolved 2026-12-07: Calendar publishes; Leave replicates.
2. ~~Is the work-arrangement link from a person to a calendar Leave's (recommended), or Organisation's through locations?~~ Resolved 2026-12-07: Organisation's, through locations.
3. ~~Which leave types and accrual rules does the first slice need?~~ Resolved 2026-12-08: the NES leave types.
4. ~~Who may approve, adjust balances and configure types?~~ Resolved 2026-12-08: managers approve their team's requests; the HR administrator role adjusts balances and configures leave types.
   The wider role model is still shared with People.
5. ~~How should non-accruing NES types (per-occasion compassionate leave, a yearly family and domestic violence entitlement, unpaid parental leave) be modelled?~~ Resolved 2026-12-08: deferred; the first slice has only annual and personal/carer's leave, which accrue.
6. Are casual employees excluded from paid annual and personal/carer's leave, as the NES does?
7. Long service leave comes from state and territory law, not the NES: is it out of the first slice?

## Verification

None.
This feature is not agreed.

## Usage guide

None yet.
