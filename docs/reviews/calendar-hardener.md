# Calendar hardener evidence

Status: both mutation levels executed; nine equivalent/platform survivors and one
unreachable mutation reviewed as scoped exceptions by the parent. Final QA remains pending.
Date: 2026-12-06 (Australia/Brisbane).

## Scope and purpose

This stage applies `aln-hardener` to **every method in**
`src/Calendar/Calendars.Domain/HolidayCalculation.cs`, `CustomCalculation.cs` and
`HolidayRule.cs`: Gregorian/lunar/substitution kernels, the closed custom AST and
its evaluation, and validated rule parsing. This is AC-19's **focused critical
calculation mutation scope**, supporting the independent substantial Calendar
widget and [Project Goal](../vault/Project%20Goal.md). It does not establish mutation
proof for the entire HTTP API, SQLite adapter, widget UI or runtime.

Stryker.NET 4.16.0 was actually run at unit and Reqnroll acceptance levels. The
checked-in `tests/Calendar/Calendars.Domain.Tests/stryker-config.json` and
`tests/Calendar/Calendars.Acceptance/stryker-config.json` retain all three whole-file targets;
no mutation operator, method or survivor is excluded. The default Standard mutation
level and coverage analysis were retained. Each run uses four test sessions.
The local CLI help was inspected: output and skip-version-check are CLI-only;
the configuration requires the `stryker-config` root.

The acceptance filter `Category=AC-5|Category=AC-6|Category=AC-7|Category=AC-8`
selected **73 actual passing scenarios initially and 74 finally, zero skips**.
It covers all calculation and validation cases in those categories without
launching browser/Podman workflows per mutant. The additional Gherkin scenario
executes the agreed public-domain boundary directly; the original HTTP-backed
calculation scenarios remain included. A direct test-only domain project reference
was needed because Stryker could not identify the mutable transitive reference.

## Actual mutation results

Reports, profile/platform evidence, regression TRX files, final TRX files, source-
mapped survivor ledgers and exact scoped status JSON are retained under
`TestResults/2026-12-06/calendar-hardener` (ignored execution evidence).

| Run/report directory | Score | Killed | Timeout | Survived | No coverage | Compile error | Auto block ignored |
| --- | ---: | ---: | ---: | ---: | ---: | ---: | ---: |
| unit-initial | 65.48% | 258 | 0 | 69 | 67 | 25 | 27 |
| acceptance-initial | 75.38% | 297 | 0 | 74 | 23 | 25 | 27 |
| unit-expanded | 95.94% | 378 | 0 | 14 | 2 | 25 | 27 |
| unit-candidates (final meaningful unit run) | 97.44% | 380 | 1 | 9 | 1 | 30 | 29 |
| acceptance-final | 97.44% | 380 | 1 | 9 | 1 | 30 | 29 |

These are the actual scores, **not 100% or zero Stryker survivors**. Both final
reports have identical scoped outcomes. Mutant 449 (`lunarYear++` to
`lunarYear--`) is detected by timeout; it is not claimed as assertion-killed.
The tool's console table misleadingly rolls ignored/out-of-scope entries into its
survived column. Counts above are read from the JSON statuses in the three scoped
files only; 333 mutants in other source files were excluded by the agreed filter.
Compile errors and automatic block-filter ignores are reported separately and are
not counted as killed. No whole-kernel safe-mode exclusion exists in the final runs.

An intermediate `unit-final` run triggered Stryker safe mode when mutating a local
variable assignment inside a try/catch. That run is retained but **not accepted as
proof**. Extracting nullable `LunarDate` preserved behavior and allowed a complete
kernel run without that exclusion; the final reports supersede the intermediate run.

## Gaps closed and regressions corrected

`CalculationMutationContracts.cs` is linked once into unit and acceptance projects;
`MutationContractTests` and `CalculationMutationSteps` exercise public domain APIs.
The exact old ID -> new ID/status mapping is in `unit-survivor-followup.csv` and
`acceptance-survivor-followup.csv`; each original survivor/no-coverage entry is
retained, including mutations whose source moved during the candidate refactoring.

| Mutation family / original example IDs | Meaningful contract added |
| --- | --- |
| Parser rule dispatch, month/day/week/weekday/offset bounds and exception filters (730–801) | Valid/invalid edge matrices call `HolidayRule.Parse`, assert acceptance and owned unchanged documents, reject invalid inputs. |
| Conditional branch equality (367, 369, 372, 375) | Each comparison runs below, at and above its threshold and checks the selected date. |
| Empty conditional/composite, unknown operators/formulas, missing fields, overflow diagnostics (275, 281–293, 323, 345–351, 379, 419–427, 522–523) | Exact typed error codes and actionable nonempty diagnostics; missing-field diagnostic identifies the missing field. |
| Gregorian supported-year endpoints (391, 393) and computus arithmetic (572, 574, 575) | Years 1/9999 remain valid; 0/10000 fail. Independent Gauss computus matches the production Meeus/Jones/Butcher algorithm for every year 1583–9999. |
| Lunar range, calendar metadata, month/day limits, leap-month mapping and boundary inclusion (430–517) | Independent Gregorian-day scan for each profile across representative, earliest and latest full supported Gregorian years, including day 29/30 and final months; exact sorted dates and profile names, distinct Chinese leap months, invalid parameter diagnostics. |
| Ordinary versus sacred custom substitutions (627, 631) | Ordinary Saturdays in January/December and on days 1/25 keep the documented nearest-weekday handling. |

The independent day scan exposed real defects: Hebrew Gregorian **1583 month 1
(day 1)** failed when the first intersecting lunar-year candidate preceded the
profile minimum; Hijri **9999 month 12 (day 1)** failed when a later intersecting
lunar year's month exceeded its bounded supported months. Both Gregorian years
have valid occurrences. Recorded observed failing public-domain and Gherkin runs
precede the production fix (`expanded/hebrew-boundary-red.trx`,
`expanded/unit-oracle.trx`, `expanded/acceptance-expanded.trx`, and the later
`expanded/acceptance-boundary-green.trx`, whose name notwithstanding records a
**failed** Hijri boundary run). The correction converts each validated candidate
through `LunarDate`, returning no candidate for a date outside the profile while
continuing the other intersecting lunar years. Invalid rules retain typed failures;
a year outside the full profile range is still explicitly unsupported.

## Remaining exact mutations and evidence

The following nine survivors remain visible in **both final JSON reports**. No
behavior-changing survivor has been identified among them; the classifications
are supplied for review rather than suppressing mutations or changing the score.

| ID / file:line | Mutation | Classification and evidence |
| --- | --- | --- |
| 327 / CustomCalculation.cs:55 | remove `checked` around offset multiplication | Mathematical equivalence: regex digits are unsigned, `int.Parse` bounds them to 0..Int32.MaxValue; multiplying by +1/-1 cannot overflow. Oversized digits still fail parsing. |
| 328 / CustomCalculation.cs:55 | multiply by sign becomes divide by sign | Mathematical equivalence: the only possible divisor/multiplier is +1/-1; unsigned parsed digits cannot be Int32.MinValue. Both operations give the same integer. |
| 435 / HolidayCalculation.cs:37 | `end > MaxSupportedDateTime` -> `>=` | Endpoint equivalence: `end` is December 31 at midnight; each supported profile maximum ends at 23:59:59.9999999, so equality is impossible. Actual bounds/ticks are retained in `profile-boundaries.json`. |
| 452 / HolidayCalculation.cs:47 | remove `actualMonth == 0` branch's `continue` | Redundant rejection: absent Chinese leap month maps to 0; `LunarDate` rejects month 0 via the calendar range exception and returns null. Leap-month absence tests still require explicit no-occurrence failure. |
| 476 / HolidayCalculation.cs:60 | candidate month/day guard `||` -> `&&` | Redundant guard: the underlying calendar conversion/month query rejects either invalid component; the same helper catches its ArgumentOutOfRangeException and returns null. Boundary/no-occurrence day-scan contracts exercise both cases. |
| 482 / HolidayCalculation.cs:63 | remove catch's `return null` block | Instrumentation/default-return equivalence: Stryker's compilable block-removal mutant returns the same nullable default null. Hebrew1583 and Hijri9999 regression contracts exercise that catch and still retain the valid other candidate. |
| 487 / HolidayCalculation.cs:68 | remove explicit `HijriAdjustment = 0` initializer | **Current-platform equivalence only**: the actual Windows environment default is 0 (`platform-hijri-default.json`), and all exact zero-adjustment date contracts pass. Explicit production zero remains essential for other host settings and was preserved. This is not universal mutation proof for nonzero-default environments. |
| 523 / HolidayCalculation.cs:82 | null-text fallback `""` -> `"Stryker was here!"` | Closed-grammar equivalence for calculation/parsing: both strings are rejected by every caller (kind/profile/type/formula/condition/composite operation). Null-kind public calculation test covers the fallback; all callers were inspected. Neither string is a supported token. |
| 754 / HolidayRule.cs:23 | remove catch's `return null` block | Instrumentation/default-return equivalence: null is the default reference return. Public parser contracts exercise missing fields, wrong kinds, invalid dates and overflow and require null. |

The one **NoCoverage** mutation is **376 / CustomCalculation.cs:91**, changing
`ComparisonCondition.CompareOrder`'s default from false to true. It is unreachable
through the public parser: the private AST can be constructed only with the regex
operator set `>=`, `<=`, `==`, `!=`, `=`, `>`, `<`; equality/inequality dispatch
consumes three tokens and the order dispatch covers the remaining four. No private
reflection test or unsupported public token was invented to make it execute.

### Parent exception review

Reviewed on 2026-12-06 against the public parser, private AST, candidate conversion
and retained profile evidence. Accepted IDs 327/328 as bounded sign arithmetic,
435 as impossible endpoint equality, 452/476 as equivalent calendar rejection,
482/754 as nullable/reference default-return instrumentation artifacts, 523 as
equally unsupported grammar tokens, and 376 as unreachable through the closed AST.
ID 487 is accepted **only as an environment-limited mutation exception**: the
explicit zero adjustment stays in production; the passing Windows/default-zero
tests do not prove removal safe on other host settings. No behavior-changing
survivor remains identified within the focused scope. The actual score remains
97.44%; this review does not turn it into a zero-survivor or universal proof claim.

## Cleanup and verification after the correction

Actual OpenCover from the final 84-test domain run was filtered, without altering
sequence visits or complexity, to the two production methods touched by the fix.
The skill's unmodified `Get-CrapScore.ps1 -Threshold 30 -FailOnRisky` reports:

| Method | Complexity | Sequence coverage | CRAP |
| --- | ---: | ---: | ---: |
| Lunar | 22 | 100% | 22 |
| LunarDate | 4 | 100% | 4 |

**0/2 above 30**. `crap-scoped/coverage.opencover.xml`, raw coverage and `crap.log`
are retained. Actual JetBrains dupfinder 2021.2.3 scanned **132 files**; no duplicate
fragment touches Calendar or the new shared calculation contracts. Remaining groups
are entirely existing Runtime/Calculator/spike tests; report/log are retained.

Final ordinary test runs: **domain 84, filtered acceptance 74, HTTP/SQLite 21 all
pass with zero failures/skips**. This stage did not run final QA or claim all
broader suites rerun. Parent owns final spec/vault reconciliation and the fresh
Chrome/HTTPS/Podman acceptance/QA run against rebuilt images. The known unrelated
Runtime.Acceptance missing bindings remain outside scope. External Runtime edits,
architecture tests, property tests, tools and its concurrent mutation process were
not changed or stopped. No Calendar ports or builds remain running at handoff.

Reproduction (run each mutation command from its corresponding test directory):

```powershell
dotnet stryker --config-file stryker-config.json --skip-version-check --output ../../TestResults/2026-12-06/calendar-hardener/unit-candidates
dotnet stryker --config-file stryker-config.json --skip-version-check --output ../../TestResults/2026-12-06/calendar-hardener/acceptance-final
```
