# Calendar widget

Status: In progress — 2026-12-05. Full agreed scope retained; verification ongoing.

## Problem and outcome

Add a substantial independent widget based on `M:/Shell/Plugin/Calendars`, proving
the current MyShell contract, SDK, MVVM presentation and lifecycle with much more
than the calculator. This advances the [Project Goal](../vault/Project%20Goal.md).
Preserve the reference's non-organisation functionality; do not reduce it to a
read-only/simple holiday demonstration.

## Agreed scope

Owner confirmation: “yes. the other implementation assigns calendars to organistion
sites, and I don't need that functionality.” When asked to defer lunar/custom
rules, the owner rejected the reduction: “I did say I wanted a more complex widget
to prove the current implementation, dumbing it down would skip that”.

Port the existing C# functionality, removing organisation/site assignments,
identifiers, selectors, resolution and dependencies. Calendars are standalone.
Keep jurisdictions, holiday definitions, all calculation families, substitutions,
generation/preview, calendar setup, working patterns and custom calendar holidays.
Use the current schema-driven Widget.Contracts and bundled WidgetSdk, stateless
backend capabilities, page-owned view models and current engineering standards.
Source code is reference material: preserve capabilities, not known calculation
defects, placeholder implementations or old shell/organisation dependencies.

Routine engineering choices: a widget-owned SQLite catalog behind a persistence
interface, date-only business dates plus calendar time-zone metadata, explicit
revision-based concurrency, and separate domain/infrastructure/HTTP/presentation
modules. SQLite is this widget's local adapter, not an ecosystem-wide data-store
decision. No server-side user/view state. The existing runtime and its current
dirty work are outside this feature's editing scope.

## Acceptance criteria

- AC-1: Calendar is a valid independently packaged container widget with a manifest,
  runtime-only hosting declaration, image/hash release and bundled current SDK.
  It installs while the shell/calculator run and exposes multiple declared views.
- AC-2: No organisation/site assignment, identifier, selector, resolution service,
  referenced project/package or domain entity is required or exposed.
- AC-3: Create/read/update/delete jurisdictions with code/name/type, parent,
  time zone, active state, filtering/paging and revision checks. Reject cycles,
  duplicate sibling codes and invalid referenced parents/time zones.
- AC-4: Create/read/update/delete public-holiday definitions, jurisdiction
  observation rules, local names/effective dates, active state and reference notes.
  Validate referenced jurisdictions and require the data appropriate to each rule.
- AC-5: Fixed-date, nth/last-weekday and Easter-offset calculations work, including
  leap-year boundaries and absent fifth-weekday dates, with typed errors.
- AC-6: Chinese, Islamic/Hijri and Hebrew lunar rules work over their supported
  calendar ranges. Reject invalid/unsupported input explicitly. A Gregorian-year
  query includes the distinct lunar occurrences actually falling within it.
- AC-7: Custom formulas, ordered conditional rules and composite FIRST/LAST/AVERAGE
  rules supported by the reference are available; validate malformed/unsupported
  expressions without evaluating arbitrary program code.
- AC-8: Support the reference's observation/substitution families, including no
  substitution, Monday, Friday, nearest workday, sacred-date and custom handling.
  Apply jurisdiction inheritance and effective-date rules. Show calculated and
  observed dates separately and flag coincident holidays rather than hiding them.
- AC-9: Generate/filter holidays by jurisdiction and year, with optional definition
  selection, and preview a definition over multiple years. Include ancestor
  jurisdiction definitions once. Inactive/unobserved definitions do not generate.
- AC-10: Create/read/update/delete standalone calendars with name, primary
  jurisdiction, time zone, working weekdays/hours and active state. No org/site
  ownership or access to the organisation plugin is involved.
- AC-11: Create/read/update/delete calendar holidays with calendar/date/name/type,
  one-off or annual recurrence, notes and active state. Query by calendar/range;
  annual recurrence expands into the queried years and respects date boundaries.
- AC-12: Browse calendar detail and month/year/date-range presentations combining
  jurisdiction public holidays, custom calendar holidays and working patterns.
  View navigation/selection/edit state is held by independently testable view models.
- AC-13: List/detail/editor/generation workflows cover the above capabilities,
  including lunar/custom rule forms. Display validation, empty/loading/error and
  stale-edit feedback. Replacing presentation markup does not change domain logic.
- AC-14: Durable catalog data survives service restart and same-container stop/start.
  Concurrent updates cannot silently overwrite each other; referenced records cannot
  be deleted leaving dangling calendars/holidays/child jurisdictions. Requests are
  stateless; no mutable singleton catalog or per-user backend interaction state.
- AC-15: Declared presentation commands, such as Refresh/New/navigation actions,
  invoke the same view-model actions as visible controls using the bundled SDK's
  exact-origin/parent-window receiver and correlated acknowledgement behavior.
- AC-16: The calculator remains usable while Calendar is installed, unavailable,
  restarted or removed. The shell exposes view/contribution details in dev tools
  and returns home if the active Calendar view is removed.
- AC-17: Domain types prevent invalid rule/state combinations; pure calculations
  return typed failures mapped to ProblemDetails. HTTP/file/database operations
  honor cancellation. Hosts stay thin and dependencies point inward.
- AC-18: Build/publish/package commands and a VS Code scenario are documented and
  exercised. Widget data is separate from image artifacts. Container `/data` storage
  preserves same-container restarts; cross-installation data migration/reattachment
  is not silently added to or promised by the existing runtime contract.
- AC-19: Public HTTP, pure-domain, persistence, view-model and browser tests pass;
  acceptance/QA scenarios exercise the complete workflows. Run the full .NET
  gauntlet for this public/durable-data feature, including CRAP <=30, duplication,
  dependency direction and focused critical calculation mutation checks.
- AC-20: Fresh real Chrome/HTTPS/Podman validation proves install → manage and
  calculate → use alongside calculator → unavailable/recover → remove. Tests touch
  only their resources and never alter certificate trust. Docs and evidence agree.

## Australian sample data (developer-only) — agreed 2026-12-06

The owner wants realistic data to test the widget's data handling without manual
entry: a button, shown only while the shell's developer tools are open, that loads
all known Australian public holidays into an "Aussie" calendar. Agreed in
conversation (2026-12-06), one decision at a time:

- AC-21: The widget contract lets a view command be marked `developerOnly`
  (optional, default false; contract stays v1). The shell shows such commands only
  while developer tools are open and runs them through the existing presentation
  bridge like any other command. A hidden command cannot be dispatched.
- AC-22: Calendars declares a developer-only **Load Australian holidays** command in
  its Calendars view. It creates jurisdiction Australia (no time zone) and the eight
  states and territories (parent Australia, each with its own zone), holiday
  definitions as real rules, and calendar **Aussie** (Australia, Australia/Sydney,
  Monday–Friday 9–17). Running it again creates nothing new: jurisdictions match by
  code, definitions and the calendar by name, and existing records are not changed.
- AC-23: A jurisdiction's time zone is optional. Holidays are date-only, so no zone
  is needed to calculate them; the zone pre-fills a new calendar's zone, and a
  smaller jurisdiction's zone supersedes its parent's. A calendar still requires a zone.
- AC-24: A calendar's date view also lists holidays of its jurisdiction's
  descendants, each labelled with the jurisdictions it applies to. Only the
  calendar's own jurisdiction chain (and its custom holidays) decides working days
  and coincident-holiday warnings.
- AC-25: Substitution follows Australian practice. New rule `additionalMonday`: a
  weekend holiday stays a holiday and the next free weekday is added. Weekday
  substitutes (`moveToMonday`, `additionalMonday`) skip weekdays already taken by
  another holiday of the same jurisdiction, so Christmas on Saturday and Boxing Day
  on Sunday give Monday and Tuesday. This supersedes the earlier collision scenario
  "~~neither holiday is silently removed or shifted to an invented date~~": two
  holidays calculated on the same weekend day now take Monday and Tuesday. Both stay
  visible and are still flagged as coincident, now also when they share only a
  calculated date (AC-8 still holds).
  Correction agreed 2026-12-06: rule `moveToMondayWithAdditionalWeekend` (used by the
  ACT's Anzac Day) moves a weekend holiday to the next free weekday under its own
  name and keeps the weekend date as the "Additional public holiday for <name>".
  ~~The ACT's Anzac Day used `additionalMonday`~~, which held the right days but
  named the Monday as the additional day; in 2027 Monday 26 April is Anzac Day and
  Sunday 25 April is the additional holiday. Each additional holiday states its
  `additionalDate`.
- AC-26: For 1 December 2026 – 30 December 2027 the loaded data reproduces, for every
  state and territory, the dates published by the
  [Fair Work Ombudsman](https://www.fairwork.gov.au/employment-conditions/public-holidays/2027-public-holidays)
  (2026 and 2027 pages, retrieved 2026-12-06). Not loaded, by agreement: part-day
  holidays (Christmas Eve and New Year's Eve evenings), holidays observed only in
  some areas (Royal Queensland Show, Royal Hobart Regatta and Show, Tasmanian
  Recreation Day), Victoria's AFL Grand Final Friday (set each year by the
  government) and Tasmania's Easter Tuesday (public service only).
## Events, retirement and UUIDv7 — agreed 2026-12-09

Amendment from the [event-delivery agreement](event-delivery.md), confirmed by the owner ("yes, confirmed"):
- Calendar publishes `calendar.created`, `calendar.changed` (name or active state) and `calendar.retired`, each with the calendar's id, name, `isActive` and version, and serves `/api/snapshot` with its outbox position.
- **Retire** replaces **Delete** for calendars only: confirmed, final, keeping holidays and date queries; retired calendars are hidden unless **Show retired** is ticked. Other collections stay deletable.
- New records of every kind get UUIDv7 ids; existing ids are kept.
- ~~Working days and holidays are not published in this slice.~~
  Superseded 2026-12-26 by the amendment below.

## Working days for other widgets — agreed 2026-12-26

Amendment from [Leave slice 2b](leave-widget.md), criteria S2-11 and S2-13, confirmed by the owner ("yes, confirmed, write the specs and start building"):
- Calendar publishes `calendar.workingYearChanged` for every calendar that isn't retired, active or not, for the current year and the next two: `{ calendar, year, workingWeekdays, holidays: [{ date, name }] }`.
- Holidays are the dates the calendar doesn't work because of one, by the same rule as its date queries: subdivisions' and optional holidays are left out.
  An additional day's name ends in "(additional)"; several holidays on one date are joined by commas.
- A year is published again only when it changes: with the edit that changes it, before Calendar's first request after an update, and hourly, so each January adds a year.
- A year whose holidays can't be calculated is left out, because publishing it without them would count holidays as working days.
- `/api/snapshot` adds `workingYears` and `origin`, the permanent id of Calendar's database.
  Every event carries the same `origin`, so a consumer notices that Calendar was reset or reinstalled (see [event delivery](event-delivery.md)).
- Tests: `WorkingYearTests` (rules, checked against holidays recorded independently on 2026-12-19) and `WorkingYearPublishingTests` (HTTP and storage).

## Calculation compatibility and corrections

Retain the source SDK's formula/conditional/composite vocabulary and supported
substitution behaviors. Its API domain and SDK disagree in places; use functional
SDK behavior, not the API's NotImplemented/no-op branches. Numeric errors and
unsupported dates must remain visible, never silently become January 1 or disappear.

Use .NET calendar implementations for lunar conversion rather than the reference's
approximate Chinese arithmetic. Input year means Gregorian occurrence year; test
calendar-specific month/leap handling and supported ranges. Composite AVERAGE is
the floor of mean date day numbers. Apply observation effective dates and expand
annual recurrence into the actual requested range. February 29 annual recurrence
has no occurrence in a non-leap year unless an explicit rule says otherwise.
These are documented engineering semantics, not a new reduced feature scope.

Supported-range correction verified during mutation-driven regression work
(2026-12-06): Hebrew 1583 and Hijri 9999 can include an intersecting lunar-year
candidate outside the underlying calendar's supported dates. Evaluate candidates
independently so that candidate does not suppress a valid in-year occurrence.
Invalid requested parameters and unsupported Gregorian years remain explicit
failures. Final mutation/QA evidence for the correction is still pending.

## Test boundaries

Pure calculation/domain interfaces; public HTTP with real SQLite files and restart;
presentation view models with fake service interfaces; real browser widget UI;
current runtime HTTP/SSE and real Chrome/Podman release lifecycle. No private-method
tests or fabricated red steps. Preserve the owner's runtime edits. Record actual
commands, red/green evidence and criterion-to-test mapping as slices arrive.

## Verification

### Australian sample data (AC-21–AC-26) — 2026-12-06

Developed test-first. Red runs in `TestResults/2026-12-06/samples-red`, green in
`samples-green`, planted faults in `samples-faults`, gates in `samples-gates`.
- Red, then green:
  - contract drift: the schema gained `developerOnly` before the C# record;
  - shell `visibleCommands`;
  - six domain observance tests (additional Monday, cascade, Tasmanian move, optional zone);
  - five `MONDAY_ON_OR_AFTER` formula cases;
  - eleven HTTP tests, including all eight states' official dates;
  - three view-model tests.
- Written after the implementation, so checked with planted faults, each caught:
  - the shell browser test (fault: show all commands);
  - the HTTP oracle (faults: no taken-day skip; no descendants; state holidays
    deciding working days).
- Gherkin: `AustralianSampleData.feature`, 13 scenarios with examples, on a real
  SQLite file. Two existing scenarios changed: the collision scenario follows AC-25
  (superseded wording struck through above), and generation now labels its jurisdiction.
- Results: contracts 78; calendar domain 98, HTTP 45, architecture 8, view model 24;
  calendar acceptance 136 of 139 (the two regressions found on the first run are fixed); calculator 12;
  shell unit 30, build, browser 11; runtime architecture 7, domain 58, infrastructure 9,
  acceptance 60 (15 shell-suite skipped), runtime 41 with real Podman.
- Not passing, and not caused by this change: the three platform scenarios need
  `artifacts/calendar-qa-prepared`, which only the pending calendar QA run prepares.
- Gates: CRAP 0 of 263 calendar and contract methods above 30, after extracting the
  optional-zone check (it had pushed `BuildJurisdiction` to 32); no duplication.
- The rebuilt release declares the developer-only command and installs beside the
  calculator through the real runtime and Podman; clicking it in Chrome was left to
  the owner.

Implementation is in place. **The custom multi-year offset regression is fixed;
affected mutation checks and rebuilt-image QA are pending.** The feature is not
marked complete. Evidence is dated 2026-12-05/06 (Australia/Brisbane).

Observed regression: custom `1/1 + 800` previews nominal 2025 as `2027-03-12`, but
the date query for `2027-03-12` omits it. The query's adjacent-year search does not
cover the full supported custom offset range. The correction retains that range
and derives necessary nominal years from signed AST bounds, including conditional
and composite rules. Domain 86, HTTP 34 and full acceptance 126 pass; the affected
cleaner measures 131 scoped methods at or below CRAP 30, no Calendar duplication,
eight architecture tests and a clean dependency graph. See the original
[QA failure](../reviews/calendar-qa.md), [range correction](../reviews/calendar-range-fix.md)
and [range cleanup](../reviews/calendar-range-cleaner.md). Fresh mutation and
packaged QA proof will supersede the earlier stage results below.

| Boundary/gate | Verified result |
| --- | --- |
| Domain calculations | 84 tests pass after the Hebrew/Hijri boundary correction; parent independently reran them. |
| HTTP and real SQLite | 21 tests pass after the correction. CRUD, queries, revisions, recurrence, restart and cancellation are covered. |
| View model and service | 21 Node tests pass, including stale input, request races and non-JSON unavailable responses. |
| Architecture | Eight NetArchTest assertions pass; dependency checker finds zero violations across nine source projects. Five fixed-seed CsCheck properties cover 5,000 cases. |
| Shared contract/Calculator regression | 58 contract tests and 12 Calculator tests passed at the architect checkpoint. |
| Acceptance | Full 122-scenario suite passed before the lunar correction; all 74 selected calculation acceptance scenarios pass after it. Final full-suite rerun is pending QA. |
| Browser and container lifecycle | Eight management/bridge tests, two real HTTP/SQLite workflows and real HTTPS/Podman lifecycle passed at prior checkpoints. Final source/image rerun is pending QA. |
| Cleanup | Actual OpenCover CRAP: all 121 baseline scoped methods at or below 30; changed Lunar/LunarDate methods remeasured at 22/4. No duplication touches Calendar/shared helpers. |
| Focused mutation | Both actual kernel/parser runs score 97.44%: 380 killed, one timeout, nine reviewed equivalent/platform survivors, one unreachable mutation. These are documented exceptions, not a 100% or zero-tool-survivor claim. |
| Packaging and F5 | Calendar preparation built/exported both images. New **Calendar and calculator scenario** launch/task is wired; an actual VS Code F5 keypress was not automated. Final images will be rebuilt by QA. |

The full gauntlet was selected for public capabilities and durable records.
Stage evidence: [specifier](../reviews/calendar-specifier.md),
[backend coder](../reviews/calendar-backend-coder.md),
[presentation coder](../reviews/calendar-presentation-coder.md),
[cleaner](../reviews/calendar-cleaner.md),
[architect](../reviews/calendar-architect.md),
[hardener and parent exception review](../reviews/calendar-hardener.md).
Observed red/green runs, mutation reports and browser proof are retained under
ignored `TestResults/2026-12-05`, `TestResults/2026-12-06` and run-owned artifacts.

The fresh cleaner acceptance run initially failed because the existing Podman VM
was stopped; starting that same VM restored the full passing run. Both results
remain in its report. The initial wider-solution baseline had 52 pre-existing
Runtime acceptance failures from missing bindings. Concurrent Runtime work belongs
to the owner; no solution-wide green result is claimed here.

### Acceptance coverage map

Stable AC tags in [the Gherkin feature](../../tests/Calendar/Calendars.Acceptance/Calendars.feature)
identify corresponding scenarios. Additional public-boundary proof:

| Criteria | Tests and evidence |
| --- | --- |
| AC-1, AC-2, AC-18, AC-20 | DeclarationTests, `platform.spec.ts`, exercised preparation script; final rebuilt-image QA pending. |
| AC-3, AC-4, AC-10, AC-11, AC-14 | CatalogTests, ObservationInputTests, QueryCompatibilityTests, CatalogSteps/CatalogWorkflowSteps, real SQLite restart/concurrency/cancellation scenarios. |
| AC-5, AC-6, AC-7, AC-8 | CalculationTests, LunarTests, CustomTests, SubstitutionTests, CalculationFailureTests, mutation contracts, CalculationSteps and CalculationPropertyTests. |
| AC-9, AC-12 | GenerationTests, DateBoundaryTests, KnowledgeWorkflowSteps and real-host month/year/range workflows. |
| AC-13, AC-15 | View-model/service tests, Chrome management/bridge tests, real shared-catalog/independent-view tests and all nine shell commands. |
| AC-16 | Real HTTPS/Podman lifecycle: Calculator remains usable through Calendar install, unavailability, recovery and removal. |
| AC-17 | Typed failure/cancellation tests, immutable rule/catalog construction, dependency checker and architecture tests. |
| AC-19 | Linked cleaner/architect/hardener reports; final QA pending. |

## Usage guide

[Calendar Usage](../vault/Calendar%20Usage.md) records working increments and
remaining verification. [Calendar Widget](../vault/Calendar%20Widget.md) tracks scope.
