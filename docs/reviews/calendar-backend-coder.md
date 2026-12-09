# Calendar backend coder evidence

Status: backend coder stage verified; full feature and full gauntlet remain pending.
Date: 2026-12-05. Scope: [agreed feature](../features/calendar-widget.md),
[HTTP/domain design](../decisions/calendar-port.md), reviewed Reqnroll spec.

This implements the independent substantial calendar widget needed to prove the
Project Goal's ecosystem: reusable calendar knowledge, no organisation/site
ownership, independently packaged capabilities and stateless callers.

## Source provenance and deliberate corrections

Reference: `M:/Shell/Plugin/Calendars` (read only). Adapted
`JJs.CalendarManagement.Sdk/HolidayCalculation/HolidayCalculator.cs` Gregorian
computus, fixed/nth-last-weekday kernels, DSL vocabulary, ordered conditionals,
composites and custom Christmas/New Year substitutions. Adapted the API
`PublicHolidayDefinitionService` hierarchy/selection/nonpersistent generation
workflow and the four management services' non-organisation search/order behavior.

Chinese conversion uses BCL ChineseLunisolarCalendar rather than the source
approximation; HijriCalendar has explicit zero adjustment; HebrewCalendar uses BCL
month numbering. Enumerate lunar years intersecting each requested Gregorian year
to retain both Islamic occurrences in 2008. Unsupported dates return typed errors,
never January 1. Custom rules parse into an immutable closed AST; no code evaluation.
Both camelCase and source PascalCase custom keys are accepted. Average composites
floor mean DateOnly day numbers. Sacred dates stay unchanged. Calculated/observed
dates remain separate; coincident observations have a conflicts collection.

## Delivered seams

- Immutable validated catalog aggregates and value objects in Calendars.Domain;
  typed expected calculation/catalog/generation failures. No HTTP/SQLite reference.
- `ICalendarCatalog` read/change seam; scoped SQLite adapter uses an immediate
  transaction across read, validation, revision check and commit. Cancellation
  before commit rolls back, tested with a cancelled real SQLite change callback.
  No mutable catalog/user singleton. Restart reads the same on-disk file.
- Four stateless CRUD collections, bounded queries (default 50/max 200), search,
  source order vocabulary and descending sorts, calculation-family filtering,
  calendar/type/date range filters and actual annual recurrence expansion.
- Embedded observation rules share their definition revision; deleting a definition
  deletes its owned rules. External references reject deletion with 409.
- Preview, jurisdiction hierarchy generation and daily calendar-date capabilities;
  generation does not save instances. Inclusive date ranges account for adjacent
  calculation years and Friday substitutions crossing New Year. Absent supplemental
  leap dates do not suppress other definitions' cross-year observations.
- Thin AddCalendars/MapCalendars host, declaration export, four manifest views,
  release-only port8090 hosting, health and read-only bootstrap, bundled current SDK.
  Only declared /views paths serve presentation HTML; unknown views/API remain404.
  Publish excludes the browser tool's wwwroot/.vite directory.

`CALENDARS_DATA_PATH` selects the database; development fallback is artifacts under
the application base directory. Parent packaging sets `/data/calendars.db` for
same-container persistence. Cross-install migration is outside this contract.

`/api/calendars/{id}/dates` returns `{calendar,items,conflicts}`. Each daily item has
`date,isWorkingDay,workingDayStart,workingDayEnd,holidays`. Each occurrence has
definition/calendar-holiday identity, name, jurisdictionId, year, calculatedDate,
observedDate, isSubstitute, calculationMethod, source (`public`/`calendar`) and
holidayType. Different calculated/observed days each retain the same occurrence;
only the observed day blocks work (optional holidays do not). Parent frontend
confirmed this seam before its implementation.

## Test-first evidence

Commands were `dotnet test <project.csproj> --nologo --verbosity quiet` unless noted.
Each line records observed behavior failures before its production change:

| Slice | Observed red | Observed green |
| --- | --- | --- |
| Gregorian domain rules | 8 failed / 5 passed | 13 passed |
| Exact BCL lunar dates/leap month/double Hijri | 8 failed / 18 passed | 26 passed |
| Custom DSL and all substitutions | 35 failed / 37 passed | 72 passed |
| Four real-SQLite HTTP CRUD workflows/validation/restart | 10 failed | 10 passed |
| Inheritance, preview/generation and annual/cross-year dates | 3 failed / 10 passed | 13 passed |
| Manifest/bootstrap | 1 failed / 13 passed | 14 passed |
| Source search/order behavior and overflow-safe pagination | 2 failed / 14 passed | 16 passed |
| Declared presentation paths | 1 failed / 16 passed | 17 passed |
| Oversized numeric JSON typed failure | 1 failed / 73 passed | 74 domain passed |
| Optional blank/whitespace local-name normalization | 2 failed / 17 passed | 19 HTTP passed |
| Leap-year range with absent adjacent-year leap dates | 1 failed / 19 passed | 20 HTTP passed |
| Other cross-year observations survive absent adjacent leap day | 1 failed / 20 passed | 21 HTTP passed |

Reqnroll calculation bindings initially exposed an insufficient April31 error title;
the actionable date wording was corrected after the failed acceptance run, and all
71 calculation examples passed. Management/knowledge bindings subsequently passed.

## Current verification and handoff

- `tests/Calendar/Calendars.Domain.Tests/Calendars.Domain.Tests.csproj`: 74 passed, 0 skipped.
- `tests/Calendar/Calendars.Tests/Calendars.Tests.csproj`: 21 passed, 0 skipped.
- Full acceptance run before frontend/platform bindings: 114 passed, 8 failed,
  0 skipped. The eight failures were explicitly unbound UI/platform scenarios,
  not reported as passing. Latest filtered backend acceptance run excludes these
  eight names only; its result is recorded in the stage handoff message.
- No cleaner/CRAP, architecture or mutation stages run by this coder. Fresh agents
  own those stages as requested. No final feature-complete claim.

Parent owns frontend/browser/runtime packaging evidence, solution registration,
vault and feature status reconciliation. Remaining acceptance scenario names at
backend handoff:

1. Date-range presentation agrees with month and year views.
2. Editors show recoverable loading and failure states.
3. Presentation commands accept only the shell parent.
4. Release views are inspectable and removing the active view returns home.
5. Calendar dates stay local to the selected calendar.
6. Two presentations own independent interaction state.
7. Shell commands use the supported widget bridge.
8. Calendar cooperates with the existing calculator.

No Runtime, Widget.Contracts, WidgetSdk source, calculator or reference-source
files were edited by this backend stage. No unrelated changes were committed.
