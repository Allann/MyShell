# Calendar specifier handoff

Status: review-ready specification, 2026-12-05. No production code or bindings
written; no acceptance pass claimed. This substantive independent widget proves
the Project Goal beyond calculator: start/use/stop cooperating widgets with
headless capabilities and independent presentations.

Artifacts: [feature](../../tests/Calendar/Calendars.Acceptance/Calendars.feature),
[QA procedure](../../tests/Calendar/Calendars.Acceptance/Calendars.qa.md),
[acceptance project](../../tests/Calendar/Calendars.Acceptance/Calendars.Acceptance.csproj).
Scenario tags use the canonical AC-1 through AC-20 identifiers from
[the feature specification](../features/calendar-widget.md). AC-19 is the later
pipeline/coverage gate, not a claim these unbound scenarios already pass.

Public acceptance boundary: Calendar capabilities for durable records, preview,
generation and typed expected errors; page view-model tests for per-view state;
browser plus real release/container/shell boundary for SDK commands, installation,
calculator coexistence and lifecycle. Bindings and the future production reference
`../../src/Calendar/Calendars/Calendars.csproj` belong to the coder stage. The project copies
existing net10.0/Reqnroll 3.3.4/xUnit 2.9.3 conventions. It intentionally has no
nonexistent project reference and is not added to the owner's solution in this
isolated stage. Unbound scenarios are pending work, never a legitimate green gate.

The owner explicitly includes all non-organisation functionality. Excluded:
organisation/site assignments, identifiers, selection, resolution and dependencies.
No project reference to M:/Shell is allowed. The parent owns feature/vault changes,
release packaging and solution integration; this stage leaves those files alone.

Read-only source inspected: `M:/Shell/Plugin/Calendars`, especially SDK
`HolidayCalculation/HolidayCalculator.cs`, `Common/Enums.cs`, API domain
`PublicHolidayDefinitions/JurisdictionHolidayRule.cs` and calculation service,
calendar/holiday/jurisdiction entities, holiday service and validators.

Reference corrections approved by parent as engineering semantics:

- Chinese reference calculations estimate New Year and assume 30-day months.
  Use ChineseLunisolarCalendar instead. Islamic uses HijriCalendar with explicit
  zero adjustment; Hebrew uses HebrewCalendar. Declare profiles, numbering, leap
  month handling and ranges. Gregorian requested year means every distinct
  occurrence actually in that year, not the lunar year at January 1. Invalid
  dates/ranges are typed errors. Never copy the silent January-1 fallback.
- The SDK supports six substitution choices, including its custom weekend and
  Christmas/New Year patterns. The API domain's custom branch is a stub and its
  nearest-weekday case is absent. Adopt the implemented SDK semantics consistently
  in preview and generation. This is configured behavior, not statutory advice.
- The reference calculation service ignores rule effective periods and uses an
  ambient current year for future calculation. Apply effective periods and pass
  explicit calculation years; clocks remain at edges.
- The holiday service stores recurrence but filters stored dates directly.
  Expand annual occurrences into requested ranges. February 29 is absent in
  non-leap years unless an explicit substitution is configured.
- Composite average in source averages DateTime ticks, permitting midday and
  sum overflow. Use floor of mean date day numbers, with no time zone. Unsupported
  operations and formulas are errors rather than accidental fallbacks.
- Persistence is widget-owned durable data across process restart and same
  container stop/start. No new runtime persistence contract or server-side
  per-view interaction state is authorized.
- Generation and previews return calculated occurrences without persisting
  generated instances; custom calendar holidays and catalog records persist.
  Four contributions cover calendars, jurisdictions, holiday-definitions and
  calendar-holidays; the parent owns command declarations and packaging.

Verification: six lunar date fixtures were independently enumerated day-by-day
with PowerShell/BCL calendar GetMonth/GetDayOfMonth for Gregorian 2026 and 2027,
HijriAdjustment=0. This validates the selected conversion profile, not legal
holiday accuracy. Fixed/weekday/formula examples use explicit dates and arithmetic;
the coder must first run each behavior red through the agreed public boundary.
Gherkin was parsed with the already installed Gherkin.Parser; project XML and
handoff artifact links were checked. No compile/test run is represented as successful before bindings
and production exist. Parent review is required before the coder stage.
