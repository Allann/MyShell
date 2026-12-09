# Calendar widget QA procedure

Status: executable gate **PASS**, 2026-12-06 (Australia/Brisbane), including the
fixed step 9 long-offset regression through real HTTP and the rebuilt installed
Linux image. Exact results and historical failures are recorded in
[calendar-qa](../../../docs/reviews/calendar-qa.md). Parent owns final feature/vault
reconciliation.
~~Specification only; no implementation or QA pass claimed.~~ Use a disposable data
directory, synthetic jurisdictions and explicit dates. Keep the owner's runtime
checkout and reference projects untouched. Record actual UI labels, capability
URLs, release path, image hash and evidence when converting this procedure into
the executable QA gate; none is prescribed by this specification.

1. Build and validate the Calendar release using the repository's widget release
   path. Validate its manifest/release against the current contract schema and
   verify its bundled SDK assets. Start the real shell/runtime with its supported
   container runtime. Install the calculator and prove `7 * 8 = 56`. Install the
   Calendar release through the normal shell flow. Confirm both become ready on
   distinct origins and both presentations open. Record screenshots and release
   validation output. This is the real installation gate, not a mock host.
2. In Calendar create national `TEST`, state `STATE` and local `LOCAL`, linked in
   that order. Read the hierarchy through its public capability as well as the UI.
   Change LOCAL's name and default time zone. Verify both surfaces agree. Attempt
   duplicate code, missing parent, invalid time zone and cyclic/self parent edits.
   Expect useful validation and unchanged saved data. Create and delete a separate
   unused jurisdiction to prove deletion.
3. Create, read, search, edit and deactivate an unused holiday definition; delete
   it. Create active test definitions covering every rule family. Use the feature
   file's exact fixed, nth/last-weekday, Easter and custom formula fixtures. Prove
   Sunday and fifth-weekday handling. Preview multiple years and inspect original
   dates, observed dates and errors. A non-leap February 29 and nonexistent fifth
   weekday must be explained rather than silently replaced or omitted as success.
4. Create Chinese, Islamic and Hebrew rules. Preview Gregorian 2026 and 2027
   against the feature's six explicit fixtures. Confirm the declared BCL conversion
   profiles, zero Hijri adjustment, supported ranges, deterministic month numbering
   and handling of lunar leap months. Preview Islamic 2008 and prove both in-year
   occurrences survive. Try missing parameters, invalid dates and unsupported
   ranges; expect structured errors, never January-1 fallbacks. These calculations
   are configured calendar conversions, not verified gazetted holiday data.
5. Preview all supported custom forms: EASTER with positive/negative offsets,
   FIRST/LAST weekday and fixed-date offsets. Exercise ordered conditional branches,
   default and no-match failure, leap/not-leap, every comparison and modulo. Verify
   FIRST/LAST/AVERAGE composites including an average between two dates rounded
   down. Reject empty/malformed/unsupported input and zero modulus without losing
   saved definitions. Compare direct capability results with UI previews.
6. Configure inherited national observation and a state opt-out. Confirm the
   opt-out suppresses the occurrence only in that state. Configure LOCAL's named
   sacred-date override for 2027; compare 2026, 2027 and 2028. Verify effective
   boundaries and inheritance through multiple parents. Exercise no-substitute,
   sacred-date, Monday, Friday, nearest-weekday and custom substitution against all
   feature examples, including Christmas/Boxing Day/New Year and unchanged weekday
   dates. Retain original and observed dates. Configure a collision and prove both
   holidays remain visible with a conflict indication.
7. Create `Workshop` with STATE, Australia/Brisbane, Monday–Friday, 08:00–17:00.
   Create `Other` independently. Edit Workshop's name, jurisdiction, time zone,
   working days and hours; confirm saved values through the capability. Reject
   empty working days, invalid time zone/jurisdiction and invalid/equal/reversed
   hours. Check midnight end 24:00 is accepted with a valid start. No operation or
   response requires an organisation/site identifier, selector or assignment.
8. Create, read, search, edit, deactivate and delete calendar-specific holidays.
   Cover public, bank, restricted-trading, calendar-closure and optional categories,
   notes and annual recurrence. Use the range fixture in the feature file to prove
   inclusive boundaries, active/type/name/calendar filtering and ordering. Annual
   dates expand into the requested year; one-off dates do not. Leap-day recurrence
   is absent in 2027 and present in 2028. Confirm Other's holidays remain isolated.
9. Open December 2027 month and year views. Confirm correct weekday/date placement,
   configured working days/hours, all holiday sources and substitution labels.
   Compare the month subset with the year preview and direct capability results.
   Preview and generation must not save records. Generate 2027 twice: each response
   includes each occurrence once and custom holidays remain intact. Filter by
   jurisdiction and optional definition; inherited definitions appear once.
   Change browser time zone and verify date-only holidays stay on the selected
   calendar date. Repeat previews with explicitly fixed different current dates;
   requested-year calculations must remain identical.
10. Open two Calendar presentations. Give them different calendars, months, years,
    view modes, searches and unsaved edits. Change each independently and prove the
    other keeps its transient state. Invoke every declared presentation command
    through the shell's bundled-SDK bridge. Check targeted action and correlated
    acknowledgement; unknown commands fail safely. Verify direct headless domain
    operations need no page session and UI actions reuse those capabilities.
11. Open each saved record in two editors, covering jurisdictions, definitions,
    observation rules, calendars and calendar holidays. Save editor A, then attempt
    editor B's stale update and stale delete. Expect explicit conflict and A's
    retained values. Attempt deletion of referenced jurisdictions and
    calendars; expect in-use errors with no orphaned records. Delete a disposable
    holiday then its now-unused calendar; confirm other data remains available.
12. Stop and restart the Calendar process using the same on-disk data. Re-read all
    record families and versions and compare generated results and previews.
    Stop and start the same installed Calendar container and repeat. This proves
    persistence across service restart and the existing container lifecycle; it
    introduces no new runtime-managed storage contract. Transient page drafts are
    not durable records. Simulate a write failure and verify no partial successful
    mutation is reported or left behind.
13. Make only Calendar unavailable using the existing lifecycle/test controls.
    Confirm the shell exposes its unavailable state while the calculator still
    returns 56. Restore Calendar and verify recovery. Remove Calendar normally;
    its views/commands disappear and calculator still works. Keep durable data
    expectations scoped to the agreed same-container restart behavior; do not
    invent reinstall or removal retention guarantees.
14. Attach the release and environment details, API assertions, browser evidence,
    restart/lifecycle evidence and exact commands/results to the final review.
    Run the acceptance suite, frontend/service tests, full gauntlet gates and
    executable end-to-end QA. Mark blocked or failing checks explicitly. A feature
    is complete only after the required checks and vault/spec reconciliation pass.

## Executable mapping

Run `pwsh -NoProfile -File scripts/Test-CalendarQa.ps1` from the repository root.
The gate installs locked frontend dependencies, builds the shell and bundled SDK,
publishes/packages both fresh widgets, forces ordinary production/test builds
with `--no-incremental` before `--no-build` tests, and runs the scoped suites plus every
Calendar browser test. It starts only the existing `myshell-spike` VM if stopped.
Trusted development HTTPS certificates and installed Chrome are environment
prerequisites; the harness never changes trust or creates a VM. No prepared image
or running service is a hidden prerequisite. Evidence defaults to a unique
`TestResults/<Brisbane-date>/calendar-qa/run-<id>` directory.

The numbered procedure is verified across the agreed public boundaries. Full
fixture matrices use public domain/HTTP APIs; representative workflows use real UI.
This is **not** a claim that every matrix row was entered through browser editors.
`management.spec.ts` uses an HTTP stub; `real.spec.ts` uses real HTTP/SQLite;
`platform.spec.ts` uses the real shell, HTTPS and installed Podman containers.

| Step | Executable proof and boundary |
| --- | --- |
| 1 | Preparation rebuilds/publishes/exports both images; SDK byte comparison; DeclarationTests/current contract tests; platform real install checks hash, readiness, origins, views and Calculator56. |
| 2 | CatalogTests + CatalogSteps/CatalogWorkflowSteps: complete hierarchy CRUD and invalid edits through HTTP. Management/real/platform browser workflows create and display jurisdiction records; the hierarchy edge matrix is API proof. |
| 3 | CalculationSteps, CalculationTests, CalculationFailureTests and definition lifecycle HTTP scenarios: exact fixed/weekday/Easter fixtures, invalid dates, CRUD/search/deactivation. Real UI saves/previews definitions and generates observed holidays. |
| 4 | CalculationSteps, LunarTests and shared mutation contracts: six fixtures, profiles/ranges/zero adjustment/leap months/two occurrences and boundary corrections. Real UI Chinese preview is compared directly with capability results; Islamic/Hebrew matrices are API/domain proof. |
| 5 | CustomTests/CalculationSteps + mutation contracts: all formula/conditional/composite fixtures/errors. Real UI saves composite AVERAGE and compares its preview with the direct API. |
| 6 | Observation/knowledge Gherkin scenarios and SubstitutionTests: inheritance, opt-out, effective overrides, all substitutions/collisions. Real UI adds an observation and displays original/observed dates; the full matrix is API/domain proof. |
| 7 | CatalogTests + standalone-calendar Gherkin scenarios: full edit/validation/24:00 and no organisation identifiers. Management/real UI creates Workshop and displays its working settings. |
| 8 | Calendar-holiday lifecycle/range/leap/filter scenarios + QueryCompatibilityTests: all categories and boundary matrix through HTTP. Real UI creates annual closure; management UI checks filter request wiring. |
| 9 | KnowledgeWorkflowSteps checks preview/generation repeatability, no writes, filters and fixed clocks through HTTP. Real UI compares every December date's working state and holiday names against API in month/year, then opens range view. Foreign-zone real browser tests prove placement/date-only behavior. CalendarQaTests original long-offset HTTP regression passes: nominal 2025 `1/1 + 800` previews 2027-03-12 and date query retains it. Platform repeats that assertion in the fresh installed Linux image and after same-container restart; actual responses are retained in evidence.json. |
| 10 | Real shared-catalog browser workflow proves independent selection/period/mode/search/draft and a headless call. Stub bridge test proves exact parent/origin, safe unknown commands and correlated acknowledgements. Platform invokes all nine declared commands through actual shell controls. |
| 11 | CatalogWorkflowSteps stale-update/delete matrix covers all record families and embedded observation rules through HTTP; reference safety/dependency-order deletes are HTTP proof. Browser tests cover representative stale editor feedback using a stub. |
| 12 | HTTP host recreation compares records/versions/generation. Platform actually stops/starts the same installed container and compares all four record families (including observation rules), versions, December preview and generation. CalendarQaTests injects a real SQLite insert abort through HTTP after transaction DELETE, asserts500, unchanged complete records, and successful retry. |
| 13 | Platform real shell makes only Calendar unavailable, calculates56, recovers it, removes its active view and calculates56 again; unique owned resources are cleaned. |
| 14 | Gate retains command/preparation/output logs, TRX, reporter JSON, screenshots, release files and SHA256; review links prior measured gauntlet evidence and known unrelated failures. Parent owns final vault/spec reconciliation. |

VS Code's Calendar/Calculator scenario configuration is present and its preparation
path is executed. An actual F5 debugger keypress is not automated or claimed.
