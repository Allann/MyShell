---
status: in-progress
status_date: 2026-12-06
---
# Calendar signed-offset date-range correction

Coder stage is green, 2026-12-06 (Australia/Brisbane). Later gauntlet gates,
fresh rebuilt-image QA and final vault/spec reconciliation belong to the parent;
this report does not mark the Calendar feature complete.

This corrects AC-7/AC-12 of the [agreed feature](../features/calendar-widget.md).
Keeping valid holiday knowledge visible through a Calendar's public date view
advances the [Project Goal](../vault/Project%20Goal.md). It preserves the complete
parsed custom DSL offset range rather than reducing the feature to adjacent years.

## Design and proof

`HolidayRule.OffsetBounds` states a signed interval: every successful calculation
lies between January 1 plus its minimum and December 31 plus its maximum in the
nominal year. The existing parsed custom AST owns these bounds; HTTP does not
parse the grammar. Fixed, relative-weekday and Gregorian-year lunar rules have
zero offsets; direct Easter retains its existing validated offset.

Formula bounds retain the signed integer offset. Conditional bounds union every
ordered branch and optional fallback, preserving evaluation precedence. For FIRST
the lower/upper bounds are the respective minima, LAST uses respective maxima,
and AVERAGE floors the respective means. This interval algebra is sound because
each child date has the same nominal January/December anchor bounds. Mean sums
use long arithmetic and decimal division/floor, including negative fractions;
the tested asymmetric -801/+800 mean is -1. No calculation vocabulary or existing
calculation algorithm changed.

`CandidateNominalYears` inverts that interval over the requested dates, padding
both ends by two days for observation shifts. It checks intersection with the
DateOnly domain using long day arithmetic before clamping and converting to
years. Single signed offsets usually need one or two nominal years, not a scan
of all 9,999 years. Extreme signed integer offsets return an empty inferred range
when no date can intersect. Their requested-year calculations still return typed
errors, and unsupported requested years retain `unsupported_year`.

`HolidayKnowledge.PlanDateRange` always retains each directly requested Gregorian
year with ordinary whole-generation validation. It adds inferred years per active
definition, excluding direct-year duplicates. The endpoint only iterates this
plan, performs generation and filters calculated/observed dates. Only supplemental
per-definition invalid/absent/unsupported dates may be skipped, preserving the
existing protection against an absent leap day hiding another definition's
cross-year substitution. Lunar boundary conversion code is untouched.

The final model review closed `NominalCalculation` construction: its private
constructor is exposed through `Requested(year)` and
`Supplemental(year, definitionId)`. Read-only `IsSupplemental` is computed from
the selection, so callers cannot construct a requested selection carrying an ID
or a supplemental selection lacking one. The shared domain/Gherkin contract
asserts both valid plan cases at the public `PlanDateRange` boundary. This is a
model correction without changed transport or calculation behavior.

## Observed red

Before production changes, reran the existing real HTTP/SQLite QA regression:
nominal 2025 `1/1 +800` preview is exactly 2027-03-12, but querying that date
returned no holiday. Result: **0 passed, 1 failed**, actual assertion failure.
Evidence: `TestResults/2026-12-06/calendar-range-fix/red/range-red.trx`.

Added public preview-to-date-query cases for positive/negative 800-day Formula,
ordered Conditional, fallback and FIRST/LAST/AVERAGE. Before production changes,
all seven failed with empty holiday lists; the requested-year February 29 typed
error guard passed. Evidence: `red/offset-matrix-red.trx` in that same root.
These are behavioral reds, not compilation failures.

The first new negative Gherkin fixture mistakenly used October 22; independent
`DateOnly(2029,12,31).AddDays(-800)` confirms **2027-10-23**. Corrected that
fixture, separately from the valid pre-production failure evidence. Initial
domain candidate expectations also omitted the previous/next year introduced by
the intentional two-day observation padding; corrected those expectations.

## Green verification

All evidence below is in `TestResults/2026-12-06/calendar-range-fix/green`:

| Boundary | Actual result | Evidence |
| --- | --- | --- |
| Complete Calendar domain | 86 passed, 0 failed/skipped | `domain-green.trx` |
| Complete HTTP/SQLite, including original QA red | 34 passed, 0 failed/skipped | `http-green.trx` |
| Complete Calendar Gherkin | 126 passed, 0 failed/skipped | `acceptance-nonbrowser-green.trx` |
| Focused new Gherkin after final shared-contract additions | 3 passed, 0 failed/skipped | `acceptance-range-green.trx` |

The broad acceptance command used `--filter 'TestCategory!=Browser'`, but this
feature has no Browser category; it actually ran all 126 scenarios, including
the existing browser delegation. The evidence filename is therefore misleading;
the reported count/scope here is the observed full run. This is an acceptance
run, not a fresh image/preparation/final-QA gate. The last domain and focused
acceptance reruns include every added shared assertion and the closed-selection
model. The complete HTTP suite also passed again after that model correction;
the earlier full 126-scenario run predates the closed-selection change.

The shared public-domain contract runs in both domain tests and an AC-7/AC-12
Gherkin seam. It covers every rule family, signed formulas, all conditional
branches/fallback, all composite operations, negative mean flooring, integer
extremes, years 1/9999, observation padding, active/inactive definitions, direct
year retention and supplemental de-duplication. A fixed-seed CsCheck property
samples 1,000 year/offset pairs across Formula/Conditional/FIRST/LAST/AVERAGE:
each resulting date and its +/-2-day observations retain the nominal year in
the candidate set. It also checks envelope soundness and narrow single-offset
searches. HTTP tests cover both year boundaries, +/-800-day offsets and a +1095
holiday calculated on 2028-01-01 but observed on 2027-12-31 from nominal 2025.

Commands used `dotnet test` against `tests/Calendar/Calendars.Domain.Tests`,
`tests/Calendar/Calendars.Tests` and `tests/Calendar/Calendars.Acceptance`, with TRX logging and
the evidence directories above. Focused acceptance filters match
`CalendarDateRangesPreserveSignedCustomOffsets` and
`DateViewsIncludeCustomOccurrencesBeyondAdjacentNominalYears`.
`git diff --check` passes, with only the existing solution CRLF warning.

## Handoff

Production scope: `Calendars.Domain/CustomCalculation.cs`, `HolidayRule.cs`,
`HolidayKnowledge.cs`, and `Calendars/CalculationEndpoints.cs`. Tests add
`RangeOffsetTests.cs`, `RangeCalculationContracts.cs`, a domain property,
shared-contract inclusions and AC-7/AC-12 bindings/scenarios. Existing manifests,
SDK, UI, Runtime, reference projects and unrelated external work were untouched.

Parent should run affected cleaner/architect/hardener gates, regenerate release
images and execute final QA, then reconcile [QA status](calendar-qa.md), the
feature specification, [Calendar Widget](../vault/Calendar%20Widget.md),
[Calendar Usage](../vault/Calendar%20Usage.md) and usage-index links. Existing
whole-file mutation configurations include the added HolidayRule/CustomCalculation
methods; the shared Gherkin seam exercises them for acceptance mutation too.
No later gauntlet stage was invoked by this coder stage.
