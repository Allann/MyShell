---
status: concept
status_date: 2026-12-07
---
# HR Widget Catalogue

A high-level list of HR widgets that could be built.
It is not an agreed feature; each widget needs its own feature agreement before work starts (see [[Development Workflow]]).

**Why HR serves the [[Project Goal]]:** HR is a set of separate capabilities that all draw on the same few things: people, positions, time and money.
Each capability can be its own widget.
Each one owns its data, shares context (the selected employee or position), publishes facts ("employee hired", "leave approved") and is built from the others.
If a widget is stopped, only the features that depend on it stop.
Rostering can be down while leave requests still work, which is the "losing a widget disables dependent functionality without breaking the shell" rule tested on a real domain.

Sources: general knowledge of Workday, SAP SuccessFactors, Oracle HCM, BambooHR, Employment Hero and Deputy.
These are reference material only (see [[Previous Projects]]), not a design to copy.

## Layers

Each layer uses only the layers above it, through declared dependencies (see [[Widget Composition]]).

| Layer | Purpose | Widgets |
| --- | --- | --- |
| 1. Foundation | Shared reference data | Organisation (including positions), People, Position Funding, [[Calendar Widget]] |
| 2. Employment lifecycle | Joining, moving, leaving | Recruitment, Onboarding, Contracts, Movements, Offboarding |
| 3. Time and attendance | When people work | Rostering, Timesheets, Leave, Attendance |
| 4. Pay and reward | What people are paid | Pay Rules (awards and agreements), Remuneration, Benefits, Expenses |
| 5. Talent and development | How people grow | Performance, Goals, Learning, Skills, Succession, Recognition |
| 6. Safety and wellbeing | Duty of care | Incidents, Hazards and Risk, Return to Work, Wellbeing |
| 7. Insight and service | Seeing and acting | Workforce Planning, HR Analytics, Self-Service Portal, HR Help Desk, Approvals |

## Widget summaries

### 1. Foundation
- **Organisation**: units, sites, cost centres, reporting lines, and who manages whom over time.
  Most other widgets read this.
  The calendar's organisation/site assignment, which was deliberately left out of the [[Calendar Widget]], could live here.
- **People**: employee and contractor records, contact details, emergency contacts and identity.
  Owns "person" context.
  Holds sensitive data.
- ~~**Positions**: approved positions, funding and FTE, kept separate from the people who fill them.~~
  Changed 2026-12-07: positions are part of Organisation, because people report to a position, not a person ([Organisation](../features/organisation-widget.md)).
- **Position Funding**: budgets and funding for positions, a later widget building on Organisation's positions.
  Makes funded vacancies and headcount cost visible.
- **Calendar**: already being built.
  Supplies working days and public holidays to Leave, Rostering and Timesheets.

### 2. Employment lifecycle
- **Recruitment**: requisitions against a vacant position, job adverts, applicants, interviews and offers.
- **Onboarding**: checklists, forms, equipment and access requests.
  Started by the "offer accepted" event.
- **Contracts**: employment terms, probation and contract end dates, with reminders.
- **Movements**: transfers, promotions, secondments and acting arrangements.
- **Offboarding**: resignation and termination, exit checklists and access removal.

### 3. Time and attendance
- **Rostering**: shift planning against demand, availability, skills and fatigue rules.
- **Timesheets**: recorded hours, cost allocation and approval.
  Already named in [[Widget Presentations]] as an example of composition.
- **Leave**: balances, accrual, requests, approval and team leave calendars.
  Needs People, Organisation and Calendar.
- **Attendance**: clock-in/out, exceptions and absence tracking.

### 4. Pay and reward
- **Pay Rules**: award and enterprise-agreement interpretation (penalty rates, overtime, allowances) as a headless service that others call.
- **Remuneration**: salary bands, pay reviews and modelling.
- **Benefits**: salary packaging, novated leases and other benefits.
- **Expenses**: claims and reimbursements.

### 5. Talent and development
- **Performance**: review cycles, check-ins and ratings.
- **Goals**: individual and team objectives that line up with organisation goals.
- **Learning**: courses, compliance training, certifications and their expiry.
- **Skills**: a skills and qualifications register that Rostering, Recruitment and Succession can use.
- **Succession**: key positions, ready-now candidates and talent pools.
- **Recognition**: peer recognition and service milestones.

### 6. Safety and wellbeing
- **Incidents**: reporting and investigation of injuries, near misses and hazards.
- **Hazards and Risk**: risk registers and the controls for each risk.
- **Return to Work**: managing injury claims and return-to-work plans.
- **Wellbeing**: surveys and an employee assistance directory.

### 7. Insight and service
- **Workforce Planning**: headcount and cost forecasts and scenario modelling.
- **HR Analytics**: turnover, absence and diversity dashboards, built by reading events and data from other widgets (aggregation, see [[Widget Composition]]).
- **Self-Service Portal**: a combined widget in which employees and managers see only the parts of other widgets that apply to them.
- **HR Help Desk**: questions, cases and knowledge articles.
- **Approvals**: one approvals inbox.
  Leave, timesheets, expenses and requisitions send it approval requests, and it does not own their data.

## Cross-cutting ecosystem themes

- **Shared context**: Person, Position, Organisation Unit as candidate typed context objects (see [[Shared Context]]).
- **Events**: lifecycle facts such as `employee.hired`, `position.vacated`, `leave.approved` and `employee.terminated` drive other widgets (see [[Events and Commands]]).
- **Composition examples**: Leave uses Calendar and Pay Rules.
  Self-Service combines many presentations.
  Analytics aggregates data from several widgets.
- **Degradation**: if Rostering is stopped, leave requests still work and only roster-clash warnings are turned off.
- **Security**: HR data is highly sensitive.
  Expect field-level permissions, audit trails and privacy obligations (see [[Security and Isolation]]).

## Suggested first slice (proposed)

The proposed order is People → Organisation → Leave (using the existing Calendar).
These three exercise shared context, events, composition and dependency loss.
The owner agreed on 2026-12-07 that these are good foundation boundaries.
[Organisation](../features/organisation-widget.md) and [People](../features/people-widget.md) were agreed on 2026-12-07.
~~The [Leave](../features/leave-widget.md) draft and the shared-data pattern in [[HR Shared Data]] are not yet agreed.~~
The shared-data pattern in [[HR Shared Data]] is not yet agreed.
~~Leave is next.~~
Decided 2026-12-09: Organisation is built next, using the [[Calendar Widget]] as its template, and must work independently of People.
Slice 1 is built and its automated checks pass; see [[Organisation Usage]].
Decided 2026-12-11: People follows in slices, standalone first, then People ↔ Organisation over the broker ([People](../features/people-widget.md#delivery-slices)).
Slice 1 is built and its automated checks pass; see [[People Usage]].
Agreed 2026-12-19: [Leave](../features/leave-widget.md#delivery-slices) follows in slices: standalone first (NES annual and personal/carer's leave), then over the broker once Calendar publishes working days and holidays.
~~Slice 1 is in progress.~~
Slice 1 was developed on 2026-12-19; see [[Leave Usage]].
Following People and Organisation (slice 2a) was built on 2026-12-25; the Calendar part is not yet discussed.

Open: which other widgets matter to the owner, and the target jurisdiction.

[[Ecosystem Map]] · [[Widgets]] · [[Widget Composition]] · [[Calendar Widget]]
