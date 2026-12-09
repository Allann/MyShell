---
status: reviewed
status_date: 2026-12-06
---
# Calendar signed-offset mutation hardening

Fresh affected `aln-hardener` stage for the [range correction](calendar-range-fix.md)
to AC-7/AC-12 of the [Calendar agreement](../features/calendar-widget.md).
Reliable holiday knowledge in an independent widget advances the
[Project Goal](../vault/Project%20Goal.md). Parent owns rebuilt-image and final QA;
this stage does not establish complete-feature or platform correctness.

## Scope and execution

Stryker.NET **4.16.0** runs against all methods in `HolidayCalculation.cs`,
`CustomCalculation.cs` and `HolidayRule.cs`, including the new AST envelope getters
and inverse nominal-year iterator. Both existing checked-in configurations remain
unchanged: Standard mutation operators, coverage analysis and four test sessions.
No method, operator or survivor was excluded. `HolidayKnowledge.cs` remains outside
this original focused three-file mutation scope; its public plan contract is run
by both suites, but this is not mutation proof for that file or the entire widget.

Commands, run serially from each corresponding test project directory:

```powershell
dotnet stryker --config-file stryker-config.json --skip-version-check --output ../../TestResults/2026-12-06/calendar-range-hardener/unit-initial
dotnet stryker --config-file stryker-config.json --skip-version-check --output ../../TestResults/2026-12-06/calendar-range-hardener/unit-final
dotnet stryker --config-file stryker-config.json --skip-version-check --output ../../TestResults/2026-12-06/calendar-range-hardener/acceptance-final
```

Unit discovery found **86** tests. The retained acceptance filter
`Category=AC-5|Category=AC-6|Category=AC-7|Category=AC-8` found **77** scenarios,
including the new shared range seam and signed-offset scenarios. It does not
launch browser/Podman workflows for each mutant.

Raw HTML/JSON reports and exact-status summaries are retained under ignored
`TestResults/2026-12-06/calendar-range-hardener`. `summarize.py` reads the actual
three-file JSON statuses; compile errors and automatic ignores are separate from
killed mutants. The console table also includes out-of-scope/ignored entries in
its displayed survived column, so it is not used for scoped survivor counts.

## Public contract strengthened

The initial actual unit run exposed two genuine new surviving mutations in
`CandidateNominalYears`, both at `HolidayRule.cs:61`:

| ID | Mutation | Added public-boundary assertion |
| --- | --- | --- |
| 848 | `last < MinDay` becomes `last <= MinDay` | `1/1 +2`, queried at `DateOnly.MinValue`, must retain nominal year 1: the inverse envelope touches the domain exactly. |
| 850 | `first > MaxDay` becomes `first >= MaxDay` | `12/31 -2`, queried at `DateOnly.MaxValue`, must retain nominal year 9999 for the corresponding exact touch. |

These assertions extend the existing shared `RangeCalculationContracts.SignedEnvelopes`
test used by domain and tagged Gherkin suites. They exercise the public rule API;
no private reflection or implementation-only test seam was added. Both mutations
are **Killed** in the final unit report, with `killedBy` naming
`MutationContractTests.Signed_offset_envelopes_bound_nominal_year_search`.
Production code did not change. The complete ordinary domain run passes **86/86**,
zero failures/skips (`domain-final/*.trx`).

## Actual results

| Run | Score | Killed | Timeout | Survived | No coverage | Compile error | Automatic block ignores |
| --- | ---: | ---: | ---: | ---: | ---: | ---: | ---: |
| unit-initial | 97.18% | 413 | 1 | 11 | 1 | 32 | 32 |
| unit-final | 97.65% | 415 | 1 | 9 | 1 | 32 | 32 |
| acceptance-final | 97.65% | 415 | 1 | 9 | 1 | 32 | 32 |

Both final reports have the same nine survivor mutations and the same one
unreachable mutation. Their timeouts differ: unit **856** is the candidate-year
loop decrement; acceptance **465** is `lunarYear++` becoming `lunarYear--` at
`HolidayCalculation.cs:46`. Unit kills 465 and acceptance kills 856. Both are
detected at both levels; a timeout is not counted as an assertion kill.

All testable new envelope and inverse-year mutants are detected. The conditional
and composite getter region (`CustomCalculation.cs:96–123`) has **15 killed**,
two automatic block ignores and two compile errors in each final report.
`HolidayRule.cs:48–64` has **22 killed, one timeout** at unit level and **23 killed**
at acceptance level, plus one automatic block ignore each. The formula getters
are also exercised by the shared envelope assertions. Thus public getters were
actually run in the real mutation suites; they were not silently bypassed.
Boundary IDs 848/850 are Killed in acceptance too, both naming killer identifier
`35b72d47-ce69-39be-bf74-7b2a30189445` in the raw JSON.

## Ordinary verification and handoff

An immediate post-Stryker `dotnet test --no-build` acceptance check failed **4/77**
with stale/nonordinary build artifacts (including a missing `NominalCalculation`
type and the prior lunar boundary error). The failed TRX is retained under
`acceptance-tests-final`; it is not reported as green. A fresh ordinary
`dotnet build tests/Calendar/Calendars.Acceptance/Calendars.Acceptance.csproj --no-incremental`
succeeded without warnings or errors. Repeating the same tagged `--no-build`
check then passed **77/77**, zero failed/skipped (`acceptance-rebuilt-final/*.trx`).
The final ordinary domain run also passed **86/86**, zero failed/skipped
(`domain-rebuilt-final/*.trx`). `git diff --check` passes with the existing solution
CRLF warning. Stryker/configuration files and all production source are unchanged
by this stage; the only test edit is the two shared public boundary assertions.

No final QA, image build, browser, reference-project or Runtime work was performed.
No Calendar-owned service, port listener or build was started for this stage;
the serialized mutation/test commands have exited. Parent owns final rebuilt-image
QA and reconciliation of the feature/vault verification summaries. Existing
[cleaner](calendar-range-cleaner.md) evidence is unchanged by these test-only
additions. Final scores remain **97.65%**, not zero-survivor or universal proof.

## Retained exception mapping

Parent reviewed the current mapping on 2026-12-06 and accepts the same scoped
exceptions documented in the original report. New range-method mutations are
detected at both levels. This acceptance retains the explicit platform limitation
for Hijri adjustment and does not relabel the actual 97.65% as 100%.

These are the same nine prior reviewed exceptions, with exact current IDs and
source lines below. Their reasoning and platform evidence remain in the
[original hardener report](calendar-hardener.md#remaining-exact-mutations-and-evidence).
No claim of 100%, zero tool survivors, or universal environment proof is made.

| Prior ID → current ID | File:line | Retained limitation |
| --- | --- | --- |
| 327 → 327 | CustomCalculation.cs:56 | Removing checked sign multiplication is equivalent for parsed unsigned bounded digits. |
| 328 → 328 | CustomCalculation.cs:56 | Multiplication/division by the only possible signs, +1/-1, are equivalent. |
| 435 → 451 | HolidayCalculation.cs:37 | December 31 midnight cannot equal the profiles' maximum timestamp endpoint. |
| 452 → 468 | HolidayCalculation.cs:47 | Removing the absent-leap-month continue still rejects month zero during conversion. |
| 476 → 492 | HolidayCalculation.cs:60 | Calendar conversion rejects either invalid month/day even with the weakened guard. |
| 482 → 498 | HolidayCalculation.cs:63 | Compilable removed catch return produces the same nullable default. |
| 487 → 503 | HolidayCalculation.cs:68 | Removing explicit HijriAdjustment zero is equivalent only on this default-zero Windows host. Explicit production zero remains; other host settings are not proved. |
| 523 → 539 | HolidayCalculation.cs:82 | Both fallback strings are unsupported by the closed grammar. |
| 754 → 782 | HolidayRule.cs:27 | Compilable removed parser catch return produces the same reference default. |

The retained **NoCoverage** ID **376**, `CustomCalculation.cs:92`, is the same
unreachable comparison default: the private AST can only receive parsed operators
already handled by equality or ordering dispatch. No new no-coverage mutation
exists in the range methods. Current unit timeout ID **856**,
`HolidayRule.cs:64`, changes `year++` to `year--`; it is detected by timeout,
not claimed as assertion-killed. The prior lunar-loop timeout is no longer the
timeout reported by this fresh unit run.
