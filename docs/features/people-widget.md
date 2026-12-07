# People widget

Status: Agreed, 2026-12-07.
The owner confirmed shared understanding ("yes, confirmed") of this document.

Dependencies to resolve before implementation:
- Authorization: this phase includes only the visibility concept; a full role and permission feature comes later.
- Organisation's `reportingLine` and `designation.changed` facts, from the agreed [Organisation](organisation-widget.md) specification and its designation amendment.

## Problem and outcome

Almost every HR widget needs to know who a person is.
People is the single owner of a person's identity and employment basics, so other widgets can reference a person by id and keep working when People is stopped.
This advances the [Project Goal](../vault/Project%20Goal.md): a heavily shared resource that stays independently stoppable.

## Agreed scope

Included:
- Person records: legal names, preferred name, work email and phone, personal contact details, emergency contacts and date of birth.
- Employment periods: employee number, type (employee or contractor), start date, end date and status (pending, active or departed).
  A person can have several periods over time; re-hiring adds a period to the same person (decided 2026-12-07).
- New-person requests: anyone, or another widget, can request a new person; HR approves or declines (decided 2026-12-07).
- Visibility by relationship: a first concept of who sees what, without a full authorization feature (decided 2026-12-07; see below).
- Soft delete: HR can delete a person entered in error; the record is kept and hidden (decided 2026-12-07).
- A link from a person to the login identity forwarded by the ingress, which answers "who am I?".
- Directory search, the profile view, and a developer-only command to load sample people.

Excluded:
- Full authorization and role management (a later platform feature).
- Erasure of personal data (not in this phase; decided 2026-12-07).
- Where a person sits and who manages them (Organisation).
- Pay, tax, bank and superannuation details (payroll is out of scope).
- Employee files (document management is out of scope).
- Skills, performance and leave, which other widgets own and contribute to the profile view.

## Visibility (first concept)

Decided 2026-12-07: authorization is not included, but this phase introduces the concept.

| Viewer | Sees |
| --- | --- |
| The person themselves | Their whole record |
| Their manager | The published profile (names, work contact, employee number, employment type, status and dates) and emergency contacts; not date of birth, home address or personal phone |
| HR | Every record in full, and the request queue |
| Everyone else | Name and employee number only |

- "Manager" means anyone Organisation currently publishes as the person's manager, including acting managers and job-sharers.
  People keeps a replica of Organisation's `reportingLine` facts for this.
- HR means everyone Organisation publishes as holding the `HR` designation: people filling positions in the unit named as HR, including acting occupants (decided 2026-12-07).
  People keeps a replica of Organisation's `designation.changed` facts for this.
  ~~Until authorization exists, HR is a configured list of people.~~ Superseded 2026-12-07: HR is positions, not people.
- Other widgets that show people to users apply the same rule: anyone but the person, their manager or HR sees name and employee number only.
- Editing: HR edits records.
  Self-service editing is not in this phase.

## How shared context works for People

Follows [HR Shared Data](../vault/HR%20Shared%20Data.md) and [Data Sharing](../vault/Data%20Sharing.md).

- **Owns:** person ids, profiles, employment periods, new-person requests and identity links.
- **Identifiers** ([Identifiers](../vault/Identifiers.md)): the entity id is a UUIDv7 `personId`, never shown on screen, and it stays the same for life, including re-hires.
  The business key is the employee number, which can change and is published with the profile; a re-hired person keeps theirs.
  New-person requests have their own ids and are not people until approved.
- **Publishes:** `person.registered`, `person.profileChanged`, `person.employmentChanged`, `person.departed` and `person.deleted` (a tombstone; see [Data Sharing](../vault/Data%20Sharing.md) rule 3).
  Each carries the *published profile*: id, display and preferred names, work email and phone, employee number, employment type, status, current period's start and end dates, and an entity version.
  Personal contacts, date of birth and emergency contacts are never published.
- **Snapshot:** a paged export of published profiles as of a stream position, used to bootstrap new consumers.
- **Bootstrap mode** (decided 2026-12-07): while nobody holds the `HR` designation, the installing administrator can create people directly and approve requests.
  It ends automatically when anyone holds `HR`, and returns if the HR unit ever empties, so the organisation cannot lock itself out.
  The administrator is identified by their login subject in installation configuration, which holds no personal data.
- **Consumes:** Organisation's `reportingLine` facts, to know who manages whom, and `designation.changed` facts, to know who is HR.
  ~~Nothing; People is a root widget with no dependencies.~~ Changed 2026-12-07 by the visibility concept.
  If Organisation is stopped, People uses its replica; if it has never received any, there are no managers or HR yet (see open question 5).
- **Context:** broadcasts `myshell.person` when a person is selected.
  `WhoAmI` returns the current user's person context, or none if the login is not linked.
- **Intents handled:** `ViewProfile` (myshell.person) and `RequestNewPerson`.
- **Contribution slot:** the profile view has panels other widgets fill, such as Organisation's "Placements" and Leave's "Balances".
  A panel is disabled when its widget is unavailable, and the profile itself still works.
- **When People is stopped:** consumers continue from their replicas; edits, requests and approvals wait until People returns.
  Requests are commands, so they are never queued on the requester's behalf.

## Acceptance criteria

- AC-1: People is an independently packaged widget on the current contract and SDK.
  It starts and is tested without Organisation running, using a replica seeded from events.
- AC-2: HR creates, reads and updates people with revision checks.
  Legal given and family names are required.
  Work email, when given, is unique among people who are not departed or deleted.
- AC-3: Recording an end date sets the status to departed from that date.
  Re-hiring adds a new employment period to the same person, with the same `personId` and employee number.
- AC-3a: HR can soft-delete a person.
  The person disappears from searches and pickers, references still resolve to their name, and `person.deleted` is published.
  Nothing is ever hard-deleted in this phase.
- AC-3b: Anyone can submit a new-person request, through the UI or the `RequestNewPerson` intent.
  Only HR can approve or decline it.
  Approval creates the person and publishes `person.registered`; a decline records a reason and creates no person.
- AC-3c: When approving, HR is warned about likely existing people (same name and date of birth, or same email) and can re-hire them instead.
- AC-3d: With nobody holding `HR`, the configured installing administrator can create and approve people; other users cannot.
  Once anyone holds `HR`, the administrator has no HR rights; if the HR unit empties, bootstrap mode returns.
- AC-4: Search and filter by name, employee number and status, with paging.
- AC-4a: Each viewer sees only what the visibility table allows: themselves in full, their direct reports' subset, HR everything, everyone else name and employee number.
  Acting managers and job-sharers count as managers for their dates.
  A manager sees the published profile and emergency contacts, never date of birth, home address or personal phone.
  HR is whoever holds the `HR` designation on the date, and losing the designation removes HR access.
- AC-5: Every change publishes the matching event through an outbox, at least once and with an increasing entity version.
  A test proves the protected fields never appear in event payloads or snapshots.
- AC-6: A consumer that loads the snapshot and then applies events from its position ends up with the same published profiles as People.
- AC-7: A linked login gets its own person from `WhoAmI`.
  An unlinked login gets "no person", not an error.
  One login links to at most one person.
- AC-8: Selecting a person broadcasts `myshell.person`.
  A `ViewProfile` intent opens that profile.
- AC-9: Contributed profile panels appear when their widget is ready and are disabled when it is unavailable.
  People's own fields are unaffected.
- AC-10: A developer-only command loads a sample set of people.

## Test boundaries

Headless tests of the HTTP capabilities and published events (the outbox), snapshot-and-replay conformance, table tests for visibility by viewer, view-model tests for the directory, profile and request queue, and a browser check of the contribution slot.

## Decisions

- 2026-12-07: authorization is not included, but this phase introduces the concept: a user sees their own record, a manager sees a subset, and everyone else sees name and employee number.
- 2026-12-07: no erasure in this phase, only soft delete.
- 2026-12-07: HR must approve new people; creation requests can come from anywhere.
- 2026-12-07: asked which id a re-hire gets, the owner pointed to the agreed [Identifiers](../vault/Identifiers.md) rules.
  The entity id identifies the human, so a re-hire keeps the same `personId` and gains a new employment period.
- 2026-12-07: "HR is not people, it's like managers, therefore it's positions inside a specifically named unit within the organisation."
  HR is the `HR` designation published by [Organisation](organisation-widget.md).
- 2026-12-07: managers see the recommended subset: the published profile and emergency contacts.
- 2026-12-07: the owner chose bootstrap mode, as recommended, to create the first HR person.

## Open questions

1. ~~Who may see protected fields, and who may edit them?~~ Resolved 2026-12-07 for this phase by the visibility concept.
   ~~Still open: which fields the manager's subset contains.~~ Resolved 2026-12-07: the published profile and emergency contacts.
2. ~~Privacy erasure: how does a request to forget a person reach replicas held by other widgets?~~ Answered by [Data Sharing](../vault/Data%20Sharing.md) rule 4.
   ~~Still open: what triggers erasure for a person, and what must be kept for legal reasons.~~ Deferred 2026-12-07: no erasure in this phase.
3. ~~Is a person record created only by HR, or also by Recruitment and Onboarding later?~~ Resolved 2026-12-07: requests from anywhere, HR approves.
4. ~~Can a person who left be re-hired under the same id, or must they get a new one?~~ Resolved 2026-12-07: the same id.
5. Bootstrap: approving a person needs HR, HR needs a placement, and a placement needs an approved person.
   How is the first HR person created on a new installation?
   Resolved 2026-12-07: bootstrap mode for the installing administrator while nobody holds `HR`.

## Verification

None.
Not yet implemented.

## Usage guide

None yet.
