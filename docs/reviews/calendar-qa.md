---
status: reviewed
status_date: 2026-12-06
---
# Calendar final QA evidence

Status: **PASS - final signed-offset source and rebuilt images**, 2026-12-06
(Australia/Brisbane). The original step 9 / AC-12 regression passes through real
HTTP/SQLite and the freshly installed Linux container. Parent owns final
feature/vault reconciliation and commit. This is a scoped QA verdict.

## Final executable result

```powershell
pwsh -NoProfile -File scripts/Test-CalendarQa.ps1 -EvidenceRoot TestResults/2026-12-06/calendar-qa/final-range-fixed
```

Actual script exit: **0**; `result.txt` records PASS. Ordinary production builds
(Runtime Debug, both widgets Release, Calendar Debug) and each of the six test
project builds explicitly use `--no-incremental`; tests then use `--no-build`.
All builds completed with zero warnings/errors. This avoids trusting timestamps
on stale/nonordinary artifacts left by mutation tooling. The runner requires all
TRX tests to pass and explicitly checks the original
`Step09_date_query_includes_custom_occurrence_from_two_nominal_years_earlier` result.

| Final boundary | Passed | Failed / skipped |
| --- | ---: | ---: |
| Calendar domain | 86 | 0 / 0 |
| Calendar HTTP/SQLite, including original step 9 and actual rollback | 34 | 0 / 0 |
| Calendar architecture | 8 | 0 / 0 |
| Current Widget contracts | 77 | 0 / 0 |
| Calculator HTTP/domain | 12 | 0 / 0 |
| Complete Calendar acceptance | 126 | 0 / 0 |
| Calendar view-model/service Node | 21 | 0 / 0 |
| Complete Chrome management/bridge | 8 | 0 / 0 |
| Complete Chrome real HTTP/SQLite | 2 | 0 / 0 |
| Complete Chrome HTTPS/Podman lifecycle | 1 | 0 / 0 |

All three standalone browser reporters have zero unexpected, skipped, flaky or
reporter-error results. Acceptance also delegates five successful browser workflows
(expected counts 1, 1, 1, 2, 1), with the same strict checks. The fourteen-step
mapping is in the [QA procedure](../../tests/Calendar/Calendars.Acceptance/Calendars.qa.md).

## Fresh release and source proof

Evidence root: `TestResults/2026-12-06/calendar-qa/final-range-fixed`.
`commands.log`, `output.log`, `preparation.log`, six TRX files, three browser JSON
reports, `environment.json`, `source-proof.json` and `handoff.json` retain commands,
counts, source/assembly SHA256 values, environment and cleanup proof. Shell and
SDK rebuilt; all four bundled SDK JavaScript assets match byte for byte. Both
images were exported fresh; real installation checks archives against release hashes.

| Export | Image archive SHA256 |
| --- | --- |
| Calendar 1.0.0 | `DC4DC0FBA248C36B3E8381D75AC8A244EEC048A2328B3330E7CC326753356197` |
| Calculator 1.0.0 | `05BD82D3CC9E2F591E84AEC9026B8C183B2D0BA37754211E31EC0993A970FD52` |

Calendar image ID:
`8ef1b06fcd6aac98e56a46d60ded1c1aee61b1db32a5cfeb806aea8edbe77e67`.
Calculator image ID:
`2f3f6fc83f3740031950e8de4202648965415507060e8e3777f0a39f6411aa23`.
Prepared releases are under this root's `prepared/releases`.
Windows 10.0.26300, .NET SDK 10.0.404, Node 24.18.0, installed Chrome
158.0.8127.108 and existing Podman client 6.2.0/server 6.2.1 were used.

Final platform artifacts:
`artifacts/myshell-calendar-5a21f7276185485aa3f994c83ea0fde1`;
acceptance platform artifacts:
`artifacts/myshell-calendar-7c71ed6e36c9445f8d31acf860956cca`.
Their `evidence.json` includes actual `longOffset` public preview/query responses:
`1/1 + 800`, nominal 2025, previews **2027-03-12** and the installed Linux
container's exact-date query retains the same definition, nominal year, calculated
and observed date. That exact-date response also compares equal after restart.
This proves the packaged correction beyond the Debug HTTP regression.
Existing nine command acknowledgements, distinct origins, Calculator 56 through
outage/recovery/removal, four-family/versions/generation durability, actual SQLite
ABORT rollback and real UI/API comparisons remain asserted.

## Current gates and handoff

The [range cleaner](calendar-range-cleaner.md) retains measured CRAP <=30 for
131 scoped methods including custom getters, no Calendar duplication, eight
architecture assertions and zero dependency violations across nine source projects.
The [range hardener](calendar-range-hardener.md) retains both actual **97.65%**
focused three-file mutation runs: 415 killed, one timeout, nine reviewed survivors
and one unreachable mutation each. Parent accepted the documented exact exception
mapping. Explicit zero Hijri adjustment remains. QA did not rerun mutations or
claim 100%, zero tool survivors, or mutation proof for the whole widget.

Ports 18443/5184/5185/5186 have no listeners; no `myshell-calendar-*` containers
remain (`handoff.json`). Only test-owned resources were cleaned; no global prune,
TLS bypass, certificate changes, Runtime/reference/Calculator source edits or
external-work cleanup occurred. `git diff --check` passes with the existing
solution CRLF warning. No actual VS Code F5 keypress was automated. No full-solution
Runtime.Acceptance rerun occurred; the historical 52 missing-binding baseline is
not claimed fixed or green. Parent owns final feature/vault statuses and commit.

## Superseded QA record retained for history

The following failed regression and aggregate runs are historical. Their earlier
FAIL/open/pending wording does not describe the final passing gate above. Actual
failed evidence and previous release hashes remain preserved.

Status: **FAIL — open step 9 / AC-12 regression**, 2026-12-06 (Australia/Brisbane).
The earlier passing aggregate run below is preserved, but does not supersede this
later focused failure. Parent owns the narrow production fix and final gate rerun;
no production code was changed in this QA stage.

This verifies the [agreed Calendar widget](../features/calendar-widget.md) as a
substantial independently installed widget sharing an ecosystem with Calculator,
advancing the [Project Goal](../vault/Project%20Goal.md). Full non-organisation scope
is retained. A result that drops valid calculated holidays from a date view does
not meet that goal or AC-12.

## Historical failed regression and exact reproduction

`tests/Calendar/Calendars.Tests/CalendarQaTests.cs`, test
`Step09_date_query_includes_custom_occurrence_from_two_nominal_years_earlier`:

1. Through real HTTP/SQLite create a jurisdiction, calendar and observed custom
   Formula definition `1/1 + 800`, substitution `noSubstitute`.
2. POST `/api/holiday-definitions/preview` with nominal year2025 returns200 and
   `calculatedDate: "2027-03-12"`; this exact-date assertion passes.
3. GET `/api/calendars/{id}/dates?from=2027-03-12&to=2027-03-12` returns200 with an
   empty holidays collection. The assertion requiring the same occurrence fails.

```powershell
dotnet test tests/Calendar/Calendars.Tests/Calendars.Tests.csproj --filter FullyQualifiedName~Step09_date_query --nologo --verbosity normal --logger 'trx;LogFileName=long-offset-red.trx' --results-directory TestResults/2026-12-06/calendar-qa/long-offset
```

Observed: **0 passed, 1 failed, 0 skipped**, exit1. The TRX retains request/output
evidence. `/dates` currently considers only adjacent nominal years; supported
custom offsets can exceed that interval. Do not hide the inconsistency by capping
the supported custom formula vocabulary. Dependent completion claims are paused.

## Repeatable executable gate

```powershell
pwsh -NoProfile -File scripts/Test-CalendarQa.ps1
```

The script owns preparation and test orchestration: it installs locked shell
dependencies, rebuilds the shell and bundled SDK, publishes both widgets, builds
and exports fresh Podman images, compares all four bundled SDK JavaScript assets
byte-for-byte, builds the debug real-HTTP host, runs six scoped .NET suites, the
Calendar Node suite and all three complete Chrome configurations. It rejects
browser failures, skips, flaky results, reporter errors and missing test counts.
It uses the existing `myshell-spike` machine (starting only that machine if stopped),
installed Chrome and existing trusted development certificate. It does not create
VMs, modify configuration/trust, use TLS bypasses or require manually prepared images.
The numbered [QA procedure](../../tests/Calendar/Calendars.Acceptance/Calendars.qa.md)
contains the public-boundary mapping for all fourteen steps.

The newly failing regression is automatically included in the HTTP suite on the
next gate run. A pass marker from a run before that regression was added is
historical evidence, not the current final verdict.

## Preserved aggregate results before regression

Exact executed gate:

```powershell
pwsh -NoProfile -File scripts/Test-CalendarQa.ps1 -EvidenceRoot TestResults/2026-12-06/calendar-qa/final-recovered
```

This completed with exit0 before the long-offset consistency test was added:

| Suite | Passed | Failed/skipped |
| --- | ---: | ---: |
| Calendar domain, including lunar boundary correction and properties | 84 | 0/0 |
| Calendar HTTP/SQLite, including real write rollback | 22 | 0/0 |
| Calendar architecture | 8 | 0/0 |
| Current Widget contracts (external additions included) | 77 | 0/0 |
| Calculator HTTP/domain | 12 | 0/0 |
| Full Calendar Gherkin, including real Chrome/HTTPS/Podman | 123 | 0/0 |
| Calendar view-model/service Node | 21 | 0/0 |
| Complete stub-service Chrome management/bridge | 8 | 0/0 |
| Complete real HTTP/SQLite Chrome workflows | 2 | 0/0 |
| Complete real HTTPS shell/Podman lifecycle | 1 | 0/0 |

The first gate attempt is retained under `calendar-qa/final`:122 acceptance passed,
1 failed because a browser fixture relied on an async lookup's implicit default
jurisdiction. Its trace showed `jurisdictionId:""` and HTTP400. The fixture now
explicitly selects “National fixture” in the visible observation editor. The
focused real-browser followup passed2/2, and the complete recovered gate passed
as above. No application behavior was changed to fix the fixture.

## Strengthened evidence

- Real UI lunar and custom AVERAGE previews are compared to direct public API
  results. Every December date cell's working classification and holiday names
  agree with API data in both month and year views; range UI is also exercised.
- Real shell installation uses ordinary trusted HTTPS and distinct Calendar and
  Calculator origins. All nine declared commands complete with unique correlated
  acknowledgements. Calculator returns56 during installation, Calendar outage,
  recovery and removal; removing the active Calendar view returns the shell home.
- Same installed container stop/start actually restarts its process. Four catalog
  families, including embedded observation rules and versions, December date
  preview and generation results compare equal before and after restart.
  Separate HTTP-host recreation verifies service restart against the same file.
- `Step12_database_write_failure_rolls_back_all_records_and_retry_recovers` creates
  a test-owned SQLite BEFORE INSERT trigger which raises ABORT. A valid update
  reaches the actual transaction, after its DELETE, and HTTP returns500. All four
  saved record families remain exactly equal, including versions. Dropping only
  that test trigger permits retry with the expected next version. This is genuine
  database rollback proof, not a simulated process failure or user-data/ACL change.
- Full fixture matrices and complete CRUD/concurrency/reference safety use public
  domain/HTTP boundaries. Browser suites sample the actual editors and views;
  this report does not claim that every API matrix row was entered through UI.

## Release, environment and evidence

Final rebuilt Calendar image ID:
`5c9806de4cd6a5458011b671431a7761a233face16af45b0676d9f5738895d15`.
Prepared releases are under
`TestResults/2026-12-06/calendar-qa/final-recovered/prepared/releases`.

| Export | Image archive SHA256 |
| --- | --- |
| Calendar1.0.0 | `B3012EA3A062CE41FEF95BF8795D7674B8531B7C4A27E92634036A93C63BAD21` |
| Calculator1.0.0 | `3143385DFEDE06681F09478875F6259C6EE3A0F7C7A94187CF3E5E136600CC75` |

Windows10.0.26300, .NET SDK10.0.404, Node24.18.0, installed real
Chrome158.0.8127.108; existing Podman client6.2.0/server6.2.1 machine.
`environment.json`, `preparation.log`, `commands.log`, `output.log`, six TRX files,
three standalone reporter JSON files and acceptance browser subdirectories retain
the exact results. Successful UI screenshots are in the browser evidence; platform
screenshots, runtime logs, full release, origins and all acknowledgements are in
`artifacts/myshell-calendar-2c766f6a628d4a468a8cecd1e8856594/evidence.json` and
adjacent files. The earlier aggregate platform run is
`artifacts/myshell-calendar-bf400b061c4945b399f574511f29e3eb`.

## Gates, limitations and handoff

The [cleaner](calendar-cleaner.md), [architect](calendar-architect.md) and
[hardener](calendar-hardener.md) retain their actual measured gauntlet evidence.
Focused mutation remains97.44%, with the parent's documented equivalence/platform
exceptions; QA neither reruns expensive mutation automatically nor calls it100%.
Explicit zero Hijri adjustment is retained. The existing VS Code “Calendar and
calculator scenario” configuration selects the preparation path exercised here;
an actual F5 debugger keypress was not automated or claimed.

No full-solution green claim: the known unrelated Runtime.Acceptance baseline has
52 missing-binding failures. Runtime source/tests, reference projects and external
work were not edited or stopped. At handoff no Calendar test ports18443/5184/5185/
5186 were listening and Podman listed no remaining containers. Test-owned resources
were cleaned; prepared release/evidence files remain. `git diff --check` reports
no whitespace errors (only the existing solution CRLF normalization warning).
Parent owns the production correction, subsequent final image/gate rerun, and
vault/spec/status reconciliation before committing.
