---
status: reviewed
status_date: 2026-12-06
---
# Calendar signed-offset cleaner evidence

Scoped cleaner gates pass for the [signed-offset correction](calendar-range-fix.md)
to AC-7/AC-12 of the [Calendar agreement](../features/calendar-widget.md).
Maintaining the complete custom calculation range keeps holiday knowledge usable
through an independent widget, advancing the [Project Goal](../vault/Project%20Goal.md).
Mutation and final rebuilt-image QA remain pending with the parent.

## Behavior-preserving cleanup

Fresh baseline runs passed: domain 86, HTTP/SQLite 34, complete acceptance 126;
all had zero failed or skipped tests. The final closed `NominalCalculation` model
is included. No production code needed refactoring.

The actual duplication gate found one group of three repeated setup fragments
in `tests/Calendar/Calendars.Tests/RangeOffsetTests.cs`. A private `CalendarDefinition`
fixture helper now creates the calendar and default definition. Assertions and
public HTTP behavior are unchanged. This is the only source edit by this stage.

## CRAP gate

Real coverlet OpenCover collection used the existing `coverage.runsettings` in
fresh serial domain, HTTP and complete acceptance runs. A further HTTP collection
followed the fixture extraction. Evidence root:
`TestResults/2026-12-06/calendar-range-cleaner`.

The existing `artifacts/calendar-cleaner-merge.py` unions visited sequence points
by assembly/class/method and source/IL coordinates, retaining maximum measured
complexity. Scope includes all Calendar domain, infrastructure and host methods
plus the story's shared `PresentationOrigin`; untracked feature source is included.
The skill's unmodified scorer was run against the merged actual OpenCover data:

```powershell
python artifacts/calendar-cleaner-merge.py TestResults/2026-12-06/calendar-range-cleaner/inputs TestResults/2026-12-06/calendar-range-cleaner/merged
& C:/Users/Allan/.agents/skills/aln-crap/scripts/Get-CrapScore.ps1 -ResultsDir TestResults/2026-12-06/calendar-range-cleaner/merged -Threshold 30 -FailOnRisky
```

Result: **131 scoped methods scored, zero above 30, maximum 30**. Raw collections,
`merge.log`, `merged/methods.csv`, merged XML and `crap.log` retain the measurements.
Despite `SkipAutoProps=true`, the changed custom getters are present and scored;
they were not silently omitted. All entries below have 100% sequence coverage.

| Changed calculation member | Measured complexity / CRAP |
| --- | ---: |
| `HolidayRule.OffsetBounds` | 4 / 4 |
| `CandidateNominalYears` iterator `MoveNext` | 6 / 6 |
| Custom conditional `OffsetBounds` | 2 / 2 |
| Custom composite `OffsetBounds` | 4 / 4 |
| Easter/fixed/weekday formula `OffsetBounds`, each | 1 / 1 |
| `PlanDateRange` iterator `MoveNext` | 10 / 10 |
| `NominalCalculation` constructor, Requested, Supplemental, IsSupplemental, each | 1 / 1 |
| `MapCalculations`, including coverlet's endpoint lambda attribution | 22 / 22 |

Existing lunar correction remains unchanged; fresh measured Lunar/LunarDate scores
are 22/4. The prior separately changed Calculator forwarding method is unchanged;
its prior measured score remains documented in [the original cleaner](calendar-cleaner.md).

## Duplication gate

The isolated actual JetBrains Duplicates Finder 2021.2.3 scanned **135**
hand-authored C# files. The current global tool has no `dupfinder` command.

```powershell
artifacts/tools/dupfinder/jb.exe dupfinder '**/*.cs' --exclude='**/obj/**;**/bin/**;**/node_modules/**;**/artifacts/**;**/TestResults/**;**/*.feature.cs' --output=TestResults/2026-12-06/calendar-range-cleaner/dupfinder-final.xml --show-text
```

Final result: **no duplicate fragment touches Calendar or shared story helpers**.
Eight groups remain entirely in pre-existing Runtime, Calculator and spike tests.
Initial/final XML and logs are retained, including the removed ninth group.

## Regression checks

All builds and test runs were serialized. `dotnet test <project> --nologo
--verbosity quiet` used TRX output beneath the evidence root; coverage runs added
`--settings coverage.runsettings --collect:'XPlat Code Coverage'`. Final acceptance
and domain runs used `--no-build` after their corresponding successful builds.

| Final boundary | Passed | Failed / skipped | Evidence |
| --- | ---: | ---: | --- |
| Calendar domain | 86 | 0 / 0 | `final/domain-final.trx` |
| Calendar HTTP/SQLite | 34 | 0 / 0 | `inputs/http-final/http-final.trx` |
| Complete Calendar acceptance | 126 | 0 / 0 | `final/acceptance-final.trx` |
| Permanent Calendar architecture tests | 8 | 0 / 0 | `final/architecture.trx` |

The unchanged dependency checker reports **zero violations across nine source
projects** (`dependencies.log`), using the command in [architecture evidence](calendar-architect.md).
`git diff --check` passes, with the existing solution CRLF warning.

The known full-solution Runtime missing-binding baseline was not rerun or claimed
green. Existing prepared images predate the range correction: acceptance's passing
platform delegation does not establish fresh-source release-image correctness.
No mutation, final QA, packaging, runtime, reference-project, UI or Calculator work
was performed here. Parent owns fresh hardening, rebuilt-image QA and final
specification/vault reconciliation; the complete feature remains in progress.
