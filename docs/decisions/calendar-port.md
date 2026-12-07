# Calendar widget port design

Status: engineering design — 2026-12-05. Implements the confirmed full
[Calendar widget](../features/calendar-widget.md) scope.

## Port, do not replace with a small demonstration

Use `M:/Shell/Plugin/Calendars` as the reference for supported behavior and C#
calculation logic. Reuse and adapt its fixed/relative/Easter/lunar/custom kernels,
substitution logic and management workflows. The SDK is more complete than the
API domain in several rule families; API placeholder/no-op paths do not remove
SDK functionality from this port. Record source provenance and test corrections.

Remove organisation and site assignment, lookups, selectors, dependencies and
ownership fields. Rename organization calendars/holidays to standalone calendars
and calendar holidays. Do not reference old Shell, JJs organisation or UI libraries.

## Modules

- `Calendars.Domain`: pure holiday calculations/rules, typed identities/values,
  catalog invariants and typed expected failures. No ASP.NET or SQLite dependency.
- `Calendars.Infrastructure`: SQLite catalog adapter, transactional revisions and
  referential checks. A configured on-disk database, never a singleton dictionary.
- `Calendars`: thin ASP.NET capability/static-assets host, HTTP DTO conversion,
  ProblemDetails mapping, declaration/export and bootstrap endpoints.
- Presentation ES modules: service client, separately tested view model(s), DOM
  bindings and bundled WidgetSdk receiver. Backend date/domain rules do not move
  into view event handlers. This follows the current widget presentation pattern.

SQLite is the widget's local catalog adapter behind an interface, not a new global
storage policy. Each request is stateless and loads/saves durable records. Use a
`CALENDARS_DATA_PATH` configuration override; container default `/data/calendars.db`
with `/data` declared as image storage. Stop/start of the same container preserves
data. Do not change the runtime release contract or promise cross-installation
storage reattachment. That is a separate hosting concern.

## Widget declarations

Widget `calendars`, title Calendars, version 1.0.0, contractVersion 1. Hosting is
release-only: internal port 8090, `/health`, `/widget.json`. Generate release data
from the widget's authoritative declaration, as the current calculator does.

| View | Path | Commands |
| --- | --- | --- |
| calendars | /views/calendars | refresh-calendars, new-calendar |
| jurisdictions | /views/jurisdictions | refresh-jurisdictions, new-jurisdiction |
| holiday-definitions | /views/holiday-definitions | refresh-definitions, new-definition, generate-holidays |
| calendar-holidays | /views/calendar-holidays | refresh-holidays, new-holiday |

The SDK receiver verifies exact configured shell origin and parent window and
invokes those same view-model actions. Bootstrap is `/presentation/bootstrap`,
using `MYSHELL_SHELL_ORIGIN`; standalone presentation works with no bridge configured.

## HTTP seam (camel-case JSON)

Four CRUD collections: `/api/jurisdictions`, `/api/holiday-definitions`,
`/api/calendars`, `/api/calendar-holidays`. GET collection returns
`{items,total,page,pageSize}`, with `page` default 1, `pageSize` default 50 (max 200),
`search` and optional `isActive` filters. GET/PUT/DELETE individual records use
`/{id}`. POST returns created record (201). PUT body includes the current numeric
`version`; DELETE accepts `?version=N`. Stale revisions are 409, absent records
404, invalid input 400; return ProblemDetails with stable `code` and field details.

Record shapes (ids are UUID strings; versions are increasing integers):

- Jurisdiction: `id,code,name,type,parentJurisdictionId,defaultTimeZone,isActive,version`.
  Types federal/state/territory/local/regional/special. Parent is optional.
- Calendar: `id,name,primaryJurisdictionId,timeZone,workingDays,workingDayStart,
  workingDayEnd,isActive,version`. WorkingDays is the reference weekday bitmask
  (Monday=1 through Sunday=64); working hours are whole-hour bounds as in the
  reference (start 0..23, end 1..24, start < end).
- Holiday definition: `id,name,rule,jurisdictionRules,legislativeReference,isActive,version`.
  JurisdictionRules entries: `jurisdictionId,isObserved,substituteRule,localName,
  effectiveFrom,effectiveTo,notes`. Optional names/dates are transport-level nullable
  fields; convert them into valid domain variants.
- Calendar holiday: `id,calendarId,name,holidayType,date,isRecurring,notes,isActive,version`.
  Types publicHoliday/bankHoliday/restrictedTradingDay/custom/optionalHoliday;
  `custom` replaces organisation-specific classification. Date is YYYY-MM-DD.

Rule JSON is a discriminated union:

- `{kind:"fixed",month,day}`
- `{kind:"relativeWeekday",month,week,dayOfWeek}` (week 1..5 or -1; weekday Monday=1..Sunday=7)
- `{kind:"easter",offset}`
- `{kind:"lunar",calendar,month,day,isLeapMonth}` (Chinese/Islamic/Hebrew profiles)
- `{kind:"custom",rules:{ruleType,...}}` preserving source formula/conditional/
  composite vocabulary. Parse into valid rule variants/AST rather than executing
  arbitrary code. Accept source PascalCase custom-rule keys as well as camelCase.

At a lunar profile's supported-date boundary, evaluate each intersecting lunar
year independently. An unconvertible candidate outside that profile's date range
must not hide another valid occurrence in the requested Gregorian year. Preserve
typed failures for invalid requested parameters or unsupported requested years.

Observation rules: noSubstitute/moveToMonday/moveToFriday/sacredDate/
moveToNearestWorkday/customRule. Resolve specifics from the implemented SDK paths
and make any reference inconsistency explicit in the calculation tests/handoff.

Additional capability endpoints:

- `POST /api/holiday-definitions/preview`: `{name,rule,years,substituteRule}` returns
  `{items:[{year,calculatedDate,observedDate,isSubstitute,calculationMethod}]}`.
- `POST /api/holiday-definitions/generate`:
  `{jurisdictionId,year,definitionId?}` returns `{items:[{definitionId,name,
  jurisdictionId,year,calculatedDate,observedDate,isSubstitute,calculationMethod}],conflicts:[]}`.
  Use the jurisdiction plus ancestors; deduplicate definitions and apply effective
  observation rules. Generation/preview do not persist calculated instances,
  matching the existing reference workflow.
- `GET /api/calendars/{id}/dates?from=YYYY-MM-DD&to=YYYY-MM-DD`: returns calendar
  date information combining public/custom holiday occurrences and working
  patterns. Include dates whose observed substitution crosses a year boundary.
- Calendar-holiday collection also supports `calendarId`, `from`, `to`; expand
  annual recurrence into the requested range.

If a concrete seam needs refinement for correctness, coordinate between coders
and update this design. Do not offload routine naming/schema choices to the owner.

Observation rules belong to their definition aggregate. Editing them uses the
definition's revision; deleting a definition also deletes its owned rules
atomically. Those rules do not make their own definition undeletable. External
references still block deletion (jurisdiction children/calendars/definition rules,
and a calendar's saved holidays) until explicitly removed.

## Verification and delivery

The new .NET feature uses the full aln pipeline because it adds public capability
contracts and durable user-managed records. Domain calculation, validation,
revision/transaction and date-range behavior are critical test targets. Use real
SQLite files for persistence tests and fakes only at external service seams.
The UI has pure view-model tests plus real browser workflows. Final proof installs
Calendar alongside the calculator through the current runtime with ordinary TLS.
Preserve the owner's runtime edits; report integration failures rather than quietly
rewriting unrelated runtime work.
