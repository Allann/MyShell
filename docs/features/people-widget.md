# People widget

Status: Agreed, 2026-12-07; amended 2026-12-11 (delivery slices and slice 1 details). Slice 1 developed 2026-12-11: automated checks pass and it runs packaged in the Default scenario; the check inside the shell in Chrome is pending. Slice 2 agreed 2026-12-12; ~~implementation in progress~~ developed 2026-12-12: automated and end-to-end checks pass; the Default scenario check in Chrome is pending.
The owner confirmed shared understanding ("yes, confirmed") of this document on 2026-12-07, and of the 2026-12-11 slice 1 amendments ("yes, confirmed") after eight questions, each answered "yes, as recommended".

Dependencies to resolve before implementation:
- Authorization: this phase includes only the visibility concept; a full role and permission feature comes later.
- Organisation's `reportingLine` and `designation.changed` facts, from the agreed [Organisation](organisation-widget.md) specification and its designation amendment.

## Delivery slices

Decided 2026-12-11 ("yes, as recommended"):
- **Slice 1, People standalone**, built like [Organisation's slice 1](organisation-widget.md): widget-owned SQLite storage, an outbox with published events and a snapshot, headless capabilities, the directory, profile and request-queue views, and the developer-only sample command.
  It covers person records, employment periods and re-hire, soft delete, new-person requests with HR approval and the duplicate warning, search, visibility by viewer, and bootstrap mode.
  The Organisation replica (reporting lines and designations) is fed by test fakes and sample data.
  Targets AC-1 to AC-6 and AC-10; AC-4a and AC-3d are verified against an explicit viewer.
  The viewer is the login subject in the `X-MyShell-Subject` request header, mapped to a person through identity links; without the header, the viewer is the configured installing administrator (decided 2026-12-11).
  The forwarded-identity feature will have the ingress set this header and strip any client copy; until then anyone reaching the widget can claim any subject, so authorization must exist before a shared backend holds real HR data.
  `WhoAmI` (AC-7) is therefore verified over HTTP in slice 1; only its check through the ingress waits.
- **Slice 2, People ↔ Organisation over the broker**: People consumes `reportingLine.changed` and `designation.changed`; Organisation's People replica is fed by `person.*` events, closing Organisation's AC-11.
  Slice 2 decisions (agreed 2026-12-12, "yes, confirmed"):
  - 2026-12-12 ("yes, as recommended"): Organisation's snapshot gains derived `reportingLines` and `designations` sections, every person's dated timeline, computed by the same Organisation code that publishes `reportingLine.changed` and `designation.changed`. Existing snapshot fields are unchanged. People treats those sections as authoritative, replacing its replica with them, then applies later events; it ignores the raw structure.
  - 2026-12-12 ("yes, as recommended"): paged snapshots in the [event-delivery](event-delivery.md) platform. The consumer asks for page 1, 2, … until it has them all; the runtime relays each request with `?page=n`; a snapshot reports `page`, `size` and `total`. The consumer applies every page in one transaction and records the earliest page's position, so later events are replayed and applied by version. Organisation and Calendar keep answering with a single page. Reason: one broker message holds at most 1 MB (about 2,500 profiles), and the relay fetched only People's first page of 100.
  - 2026-12-12 ("yes, as recommended"): how Organisation applies People's facts. `person.registered`, `person.profileChanged` and `person.employmentChanged` update its person replica (display name, current period's start and end); `person.departed` ends open placements as AC-8 already does; a re-hire updates start and end, and placements ended at departure stay ended. `person.deleted` hides the person from the people picker and rejects new placements for them; existing placements are kept, show the name marked "(deleted)" for correction, and nothing is ended or published automatically.
  - 2026-12-12 ("yes, as recommended"): People's snapshot is authoritative for Organisation, as Calendar's is. After bootstrap Organisation's person replica is exactly People's published profiles; a person missing from it but referenced by a placement is kept by name, marked "(unknown to People)", hidden from the picker like a deleted person, with placements left for correction; an unreferenced missing person is dropped.
  - 2026-12-12 ("yes, as recommended"): a sample never writes to a replica its source feeds. Before a widget has bootstrapped from the other, its sample seeds its replica as in slice 1, so each still works alone. Once Organisation has bootstrapped from People, its sample adds no people and fills sample positions only with people People knows who are active on the sample's baseline, skipping others without failing and reporting how many it skipped. Once People has bootstrapped from Organisation, its sample seeds no reporting lines or designations. In the Default scenario, load People's sample first, then Organisation's.
  Slice 2 acceptance criteria (agreed 2026-12-12):
  - **S2-1 People follows Organisation.** People consumes `organisation.reportingLine.changed` and `organisation.designation.changed`. From each effective date, a person's managers see them at manager level (AC-4a), and people holding `HR` get HR rights, which ends bootstrap mode (AC-3d). Placing someone in, or removing them from, the HR-designated unit in Organisation changes their rights in People.
  - **S2-2 People bootstraps from Organisation.** Organisation's snapshot carries `reportingLines` and `designations` (every person's dated timeline); its existing fields are unchanged. People installed after Organisation replaces its replica with them, then applies later events, and agrees with Organisation as at any date.
  - **S2-3 Paged snapshots.** A consumer requests snapshot pages until it has them all; the runtime relays `?page=n`; all pages are applied in one transaction and the earliest page's position is recorded. Organisation installed after People holds more than one page of people agrees with People. Calendar → Organisation bootstrapping still works unchanged.
  - **S2-4 Organisation follows People.** Organisation consumes `person.*`: registered, profile and employment changes update its replica (picker names and active dates); `person.departed` ends open placements (its AC-8) end to end; a re-hire updates the dates without restoring ended placements; `person.deleted` hides the person from the picker, rejects new placements, and marks existing placements "(deleted)", ending and publishing nothing.
  - **S2-5 People's snapshot is authoritative.** After bootstrap Organisation's replica is exactly People's published profiles; a missing person still referenced by a placement is kept by name, marked "(unknown to People)" and hidden from the picker; an unreferenced one is dropped.
  - **S2-6 Samples.** Each sample seeds its replica only before bootstrapping from the other widget. After it, Organisation's sample adds no people and skips, counting, sample people People doesn't know or who aren't active on its baseline; People's sample seeds no reporting lines or designations. Loading People's sample, then Organisation's, in the Default scenario gives one consistent sample company in both.
  - **S2-7 Organisation AC-11.** With People stopped, Organisation's org chart, people picker and placement editing for known people still work.
  - **S2-8 Declarations.** Both manifests declare what they consume, and the AsyncAPI documents (`organisation`, `people`) describe the snapshot sections, paging and consumed events.

  Slice 2 test boundaries (agreed 2026-12-12):
  - Domain (`People.Domain.Tests`, `Organisation.Domain.Tests`): applying each consumed fact, stale and repeated facts, bootstrap replacement and the "(unknown to People)" rule, `person.deleted`, the derived snapshot timelines matching the published facts, and the sample rules.
  - Platform (`Widget.Events.Tests`, `Runtime.Tests`): paged bootstrap in one transaction with the earliest position; the relay passing `?page=n`; single-page sources unchanged.
  - HTTP (`People.Tests`, `Organisation.Tests`): the snapshot sections and paging; consuming through the in-process hosts as Calendar → Organisation is tested today; AsyncAPI documents matching the payloads.
  - End to end (`EventDelivery.EndToEnd`, real broker and runtime): People ↔ Organisation in both install orders, departure ending a placement, an HR placement granting HR rights, and AC-11 with People stopped.
  - Manual: the Default scenario in Chrome, both samples in the agreed order, recorded under Verification.
- **Later platform features**: forwarded login identity (AC-7, and AC-4a and AC-3d end to end), shell context and intents (AC-8), and profile contribution panels (AC-9).
  People is not complete before then.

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
  Since 2026-12-24 also `login.linked` and `login.unlinked`: which login HR confirmed belongs to whom, by id only (see [Authentication](authentication.md)).
  Each carries the *published profile*: id, display and preferred names, work email and phone, employee number, employment type, status, current period's start and end dates, and an entity version.
  Personal contacts, date of birth and emergency contacts are never published.
- **Snapshot:** a paged export of published profiles, with their login links, as of a stream position, used to bootstrap new consumers.
- **Bootstrap mode** (decided 2026-12-07; ending changed 2026-12-24): ~~while nobody holds the `HR` designation,~~ until someone who holds the `HR` designation has a linked login, the installing administrator can create people directly and approve requests.
  It ends automatically ~~when anyone holds `HR`~~ then, and returns if the last such link or designation ends, so the organisation cannot lock itself out.
  The local owner of a personal PC keeps HR rights throughout (decided 2026-12-24; see [Authentication](authentication.md)).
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
- AC-3d (changed 2026-12-24 by [Authentication](authentication.md)): ~~With nobody holding `HR`,~~ Until someone holding `HR` has a linked login, the configured installing administrator can create and approve people; other users cannot.
  ~~Once anyone holds `HR`,~~ After that the administrator has no HR rights, except the local owner of a personal PC; if no such person is left, bootstrap mode returns.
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
- 2026-12-11: delivery in slices, as recommended (see Delivery slices): People standalone first, then People ↔ Organisation over the broker; identity, context and contribution panels wait for platform features.
- 2026-12-11: People assigns employee numbers on creation (configurable prefix and zero-padded sequence, for example `E000123`, never reused, even after soft delete); HR may change one to another unique number; requests carry none; a re-hire keeps the existing number. As recommended.
- 2026-12-11: the person record, as recommended: legal given names (one text) and family name, both required; optional preferred name; display name derived as preferred name, or first legal given name, plus family name; optional work email (unique among people neither departed nor deleted) and work phone; protected personal email, personal phone, free-text home address lines and date of birth (optional, not in the future); an ordered list of emergency contacts (name and phone required, relationship, optional email); and an optional login subject set by HR, unique across people.
- 2026-12-11: employment periods and status, as recommended: a period has a type, a start date and an optional end date (the last day worked); status is derived as at today (pending before the current period starts, active through its end date, departed afterwards); periods never overlap and only the latest may be open; a re-hire needs the latest period ended and starts after it; correcting a period's type or dates edits it with revision checks and publishes `person.employmentChanged`; a genuine change of type ends one period and starts the next; recording an end date publishes `person.departed` with the last day worked, and removing it publishes `person.employmentChanged`.
- 2026-12-11: new-person requests, as recommended: a request holds the person-record fields (legal names required), a proposed employment type and start date, a note, the requester's login subject and submission time; states are pending, approved, declined (reason required) and withdrawn (by the requester while pending), all final after pending; HR sees the queue, requesters see their own requests, others none; HR may correct fields when approving, keeping the submitted values on the request, and chooses to create a person (`person.registered`) or re-hire a departed person (`person.employmentChanged`); active or pending matches are declined; the duplicate warning matches non-deleted people on legal given and family names (case-insensitive) with the same date of birth, or on the same work or personal email; requests publish no events.
- 2026-12-11: search, as recommended: the directory lists every non-deleted person, paged (25 by default) and ordered by display name, showing each result only with the fields the viewer may see; text matches display name, legal names and employee number, case-insensitively; the status filter applies only to people whose status the viewer may see; departed people are included for everyone; deleted people are excluded but still resolve to a name by id.
- 2026-12-11: slice 1 views and sample, as recommended: **Directory** (search, status filter, paged results, opening a profile); **Profile** (sections the viewer may see; for HR Edit, Record end date, Re-hire, Change employee number, Link login and confirmed Delete; read-only for the person); **Requests** (HR's queue with duplicate warnings and create-or-re-hire approval; everyone else's own requests, **New request** and Withdraw); each with Refresh and New commands. A developer-only **Load sample people** command, adding nothing when rerun, creates Organisation's 25 sample people with the same derived `personId`s, plus departed, re-hired, contractor-to-employee, future-starter and soft-deleted cases and pending requests (one matching a departed person), and seeds linked login subjects and an Organisation replica (reporting lines and the `HR` designation) matching Organisation's sample.
- 2026-12-11: in slice 1 the viewer comes from the `X-MyShell-Subject` header, defaulting to the configured installing administrator, as recommended.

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

Slice 1 developed 2026-12-11; `scripts/Test-PeopleQa.ps1` reran all four suites from clean builds and passed.
- `tests/People/People.Domain.Tests` (74 tests, all passing):
  - AC-2: creation with required legal names and auto-assigned numbers in the configured format; work email unique among people neither departed nor deleted; date of birth not in the future; changes with revision checks.
  - AC-3: an end date makes the person departed from the next day; removing it undoes that; no overlapping periods; re-hire keeps the id and employee number and needs the latest period ended; a change of type is end plus new period.
  - Employee numbers are never reused; one login links to at most one person.
  - AC-3a: soft delete hides from search and profile but resolves to the name, and frees the login and work email.
  - AC-3b/3c: requests are submitted, withdrawn, declined with a reason and approved as a new person or re-hire with HR corrections; the duplicate warning matches on names and date of birth or email.
  - AC-3d: bootstrap mode is administrator-only, ends when anyone holds HR and returns when HR empties.
  - AC-4/4a: search and paging; the visibility table viewer by viewer, including acting managers by date and loss of HR; the status filter never reveals status.
  - AC-5 (domain): derived facts; unpublished changes publish nothing.
  - AC-7 (domain): `WhoAmI`.
  - AC-10: the sample, with Organisation's ids and a rerun that changes nothing.
- `tests/People/People.Infrastructure.Tests` (7 tests, real SQLite, all passing):
  - Changes and facts are written in one transaction; rejected changes write nothing; concurrent edits have one winner; every record round-trips.
  - Payloads are plain JSON in the shared outbox.
  - **AC-5:** protected fields never appear in any payload or the snapshot.
  - The paged snapshot includes tombstones and the stream position.
- `tests/People/People.Tests` (14 tests, in-process host, real SQLite, all passing):
  - The manifest's views and commands, with every command wired in the page, and the declared events.
  - Bootstrap mode via no header; ProblemDetails codes; HR edits, departure, re-hire, number and login link over HTTP; soft delete and name resolution.
  - **AC-4a** per viewer header; HR following the replicated designation.
  - **AC-4:** search, paging and the status filter.
  - **AC-7:** `/api/me` with linked and unlinked logins.
  - **AC-3b/3c:** the request flow.
  - **AC-6:** a consumer bootstrapping from the paged snapshot while People changes, then applying facts by version, matches People.
  - The configured number format; restart durability.
  - The AsyncAPI document matches the payloads sent (`docs/events/people.asyncapi.json`).
- `tests/People/People.Ui.Tests` (27 `node:test` tests, all passing): service routes and problem codes, the view model (searching, stale-load protection, profile, every editor, requests review and approval), and the renderer (escaping, visibility notes, HR-only actions, request actions, the duplicate warning).
- A local run of the host (2026-12-11) served the views, the bundled SDK and the API. Bootstrap mode ended after the sample, and an acting manager saw a report at manager level.

- **AC-1, 2026-12-11:** the first packaging run failed because `.containerignore` left `artifacts/people/` out of the image build context. Fixed, with a regression test in `Runtime.Tests` (see the [Default scenario](default-scenario.md) verification). `Prepare-PeopleScenario.ps1 -SkipShell` then built and exported the image, and the runtime installed it and reported it ready. Its sample loaded through the shell's ingress (30 people, 30 facts; 29 listed), and its data survived a runtime restart.

Slice 2 (developed 2026-12-12; all suites run and passing):
- **S2-1, S2-2:** `People.Domain.Tests` `OrganisationFeedTests` (5) and `People.Tests` `OrganisationEventTests` (4): the snapshot's timelines replace the sample replica and later events apply; gaining HR in Organisation ends bootstrap mode; an unknown type is recorded and ignored. End to end: Daniel Kim's HR rights come from Organisation, the administrator leaves bootstrap mode, Liam O'Brien sees Mei Chen at manager level, and placing Liam in the HR unit gives him HR rights, in `tests/EventDelivery/EventDelivery.EndToEnd/PeopleOrganisationTests.cs` (real runtime, broker and containers, both install orders).
- **S2-3:** `Widget.Events.Tests` (paged bootstrap, a missing page restarts), `Widget.Contracts.Tests` (page requests), `Runtime.Tests` and the `EventSnapshots.feature` acceptance scenario (the runtime relays `?page=n`). End to end: Organisation installed after People, holding the sample plus 101 more people (two pages at the default size of 100), agrees with People. Calendar → Organisation end to end still passes (5 of 5 in the project).
- **S2-4, S2-5:** `Organisation.Domain.Tests` `PeopleFeedTests` (8) and `Organisation.Tests` `PeopleEventTests` (5): name and date changes, departure ending placements, deletion, the authoritative paged snapshot with "(unknown to People)". End to end: Mei Chen's departure ends her placement on her last day.
- **S2-6:** both samples' fed rules (`PeopleFeedTests`, `SampleTests`), the skipped count in the API and the notice (`organisation-view-model.test.mjs`); end to end in both orders, Organisation's copy ends equal to People's profiles with no "(sample)" names left.
- **S2-7:** end to end, with People's container stopped, Organisation lists units and places a known person.
- **S2-8:** both manifests' consumes (`EventTests`, `OrganisationEventTests`); `AsyncApiTests` in both widgets check `x-consumes` against the manifest and `x-snapshot` against the snapshot each serves.
- The placement editor lists only people People knows, keeping the person a changed placement names (`organisation-renderer.test.mjs`).

Not yet verified:
- ~~**AC-1:** packaging and the container image; `scripts/Prepare-PeopleScenario.ps1` has not been run.~~ Run 2026-12-11, see above. Still to do: opening it in Chrome inside the shell.
- Use inside the shell in Chrome.
- AC-7 and AC-4a through the ingress (forwarded identity).
- AC-8 and AC-9.
- ~~Slice 2.~~ Verified 2026-12-12 (above), except the Default scenario check in Chrome.

## Usage guide

[People Usage](../vault/People%20Usage.md): running it, who you are, the sample, who sees what, the views, the API and events, checks and slice 1 limitations.
