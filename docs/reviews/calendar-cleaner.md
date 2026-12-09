# Calendar cleaner evidence

Status: scoped cleaner gates passed; later gauntlet stages remain pending.
Date: 2026-12-06 (Australia/Brisbane). Scope: the C# Calendar feature,
its tests and the shared presentation-origin extraction. This keeps the substantial
independent widget maintainable while preserving the [agreed behavior](../features/calendar-widget.md)
that exercises the [Project Goal](../vault/Project%20Goal.md).

## Behavior-preserving cleanup

The initial real OpenCover gate reported seven methods above CRAP 30 (100 scored).
The cleaner split rule validation, catalog construction/hierarchy checks, lunar
profile/month handling, substitution dispatch, holiday generation, comparison
operators and HTTP list handling into named helpers. It did not change module
boundaries or reduce calculation families.

Origin validation duplicated by Calendar and Calculator now lives in
`Widget.Contracts/PresentationOrigin.cs`; both hosts delegate to it. Shared fixed
observation test documents live in `tests/Calendar/Calendars.TestSupport`, linked into HTTP
and acceptance tests. Repeated calendar setup uses `CatalogTests.CreateCalendar`.
Public HTTP assertions exercise the supported sort fields without testing private
helpers.

The retained `shared-origin-red.log` is a compiler failure for the then-missing
helper, **not** an observed behavioral failure. The extraction preserves existing
behavior; its four valid and eight invalid origin cases subsequently pass.

## CRAP gate

Coverage collection used the repository's `coverage.runsettings` (OpenCover plus
Cobertura), real `coverlet.collector` runs and the skill's unmodified
`Get-CrapScore.ps1 -Threshold 30 -FailOnRisky`.

The resumed gate combines the final December 5 domain/acceptance coverage with
the later `coverage-complete/http` and `coverage-complete/contracts` collections.
`artifacts/calendar-cleaner-merge.py` unions actual visited sequence points by
assembly/class/method and source coordinates/IL offset; it retains maximum measured
complexity. Inputs and merge output are retained under
`TestResults/2026-12-06/calendar-cleaner/inputs` and `merged`.

```powershell
python artifacts/calendar-cleaner-merge.py TestResults/2026-12-06/calendar-cleaner/inputs TestResults/2026-12-06/calendar-cleaner/merged
& C:/Users/Allan/.agents/skills/aln-crap/scripts/Get-CrapScore.ps1 -ResultsDir TestResults/2026-12-06/calendar-cleaner/merged -Threshold 30 -FailOnRisky
```

Result: **0 of 120 scoped methods above 30; maximum 30.0**. `SortKey`, the last
previously flagged method, measures complexity 22, 100% sequence coverage, CRAP 22.
The shared origin helper measures complexity 16, 100% sequence coverage, CRAP 16.
The separately changed Calculator forwarding method was measured from a fresh
Calculator OpenCover run and filtered into `calculator-scoped`: complexity 1,
100% sequence coverage, CRAP 1; **0 of 1 above 30**. Total: 121 scoped methods.

## Duplication gate

The available current global JetBrains tool lacks `dupfinder`; the isolated real
2021.2.3 tool is used. It cannot read `.slnx`, so the actual gate scans C# source
directly, excluding build/dependency output and Reqnroll-generated `.feature.cs`.

```powershell
artifacts/tools/dupfinder/jb.exe dupfinder '**/*.cs' --exclude='**/obj/**;**/bin/**;**/node_modules/**;**/artifacts/**;**/TestResults/**;**/*.feature.cs' --output=TestResults/2026-12-06/calendar-cleaner/dupfinder-final.xml --show-text
```

Result: **126 hand-authored files scanned; no duplicate fragment touches Calendar
or the changed origin helper**. Eight groups remain wholly in pre-existing Runtime,
Calculator and spike tests. They are outside this cleanup's scope. The report and
tool log are retained beside the CRAP evidence.

## Test evidence and limits

Fresh December 6 serial runs use `dotnet test <project> --nologo --verbosity quiet`
with TRX output in `TestResults/2026-12-06/calendar-cleaner`:

| Project | Passed | Failed/skipped |
| --- | ---: | ---: |
| Calendars.Domain.Tests | 74 | 0/0 |
| Calendars.Tests (real HTTP/SQLite) | 21 | 0/0 |
| Widget.Contracts.Tests | 58 | 0/0 |
| Calculator.Tests | 12 | 0/0 |
| Calendars.Acceptance, after restoring Podman | 122 | 0/0 |

The December 5 post-refactor Calendar acceptance coverage run passed 122/122.
A fresh December 6 run passed 119 and failed three scenarios sharing the platform
workflow: the existing `myshell-spike` Podman VM was stopped, its socket refused
connections and the HTTPS shell never started. That failed run is retained as
`acceptance.trx`; it is not replaced by the historical passing result. The VM was
started explicitly with `podman machine start myshell-spike`. The complete fresh
rerun (`dotnet test tests/Calendar/Calendars.Acceptance/Calendars.Acceptance.csproj --no-build
--nologo --verbosity quiet --logger 'trx;LogFileName=acceptance-recovered.trx'
--results-directory TestResults/2026-12-06/calendar-cleaner`) passed **122/122,
zero failed/skipped**, including real Chrome/trusted HTTPS/Podman. Recovery evidence
is `acceptance-recovered.trx` and `acceptance-recovered.log` (59 seconds).

The full solution baseline is **not green**: Runtime.Acceptance has 52 failures
and 23 passes from pre-existing missing Gherkin bindings, independently reproduced
before this cleanup. Other baseline projects passed. No runtime fixes were made
and no solution-wide green result is claimed. Architecture, mutation and final QA
remain separate stages; the whole feature is not declared complete here.
