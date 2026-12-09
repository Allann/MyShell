# Calendar presentation and integration coder evidence

Date: 2026-12-05. Coder stage verified; full quality gauntlet remains pending.
Scope: [agreed feature](../features/calendar-widget.md).

The substantial Calendar widget advances the Project Goal by exercising multiple
independent presentations, reusable backend knowledge, durable widget-owned data
and independent lifecycle alongside Calculator. No organisation/site ownership,
selector, identity or dependency was introduced.

## Delivered

- Four management presentations, complete editors, observation rules, all five
  calculation families, custom Formula/Conditional/Composite JSON, all six
  substitutions, previews and jurisdiction/year generation.
- Calendar detail with saved weekdays/hours/time zone, month/year/date-range views,
  both holiday sources and calculated/observed labels. Date-only grids avoid browser
  time-zone conversion, including Gregorian years below 100.
- Independent `CalendarViewModel` state/actions and HTTP service seam. DOM bindings
  render and dispatch actions; domain calculations remain C# services. Loading,
  empty/error/retry, filters/paging, stale-editor input retention and deletion feedback.
- Current bundled Widget SDK receiver, exact configured origin and real parent
  source checks, correlated completed/rejected acknowledgements and common VM actions.
- Port8090 nonroot image with writable `/data` volume, manifest/hosting export and
  release/hash packaging. `Prepare-CalendarScenario.ps1` uses the existing first
  shell preparation path and adds Calendar. New VS Code F5 configuration preserves
  the original scenario.

## Observed red → green

View-model slices were implemented from failing behavioral Node tests (list/races,
editors, rules, service seam and date navigation), retained under dated TestResults.
The suite grew to 21 passing tests. Browser management scaffold first failed for
missing headings/editors; complete UI subsequently passes its Chrome workflows.
Holiday filter controls failed before adding their UI bindings. Real integration
caught and corrected optional blank local-name handling (backend HTTP regression).

The real shell's existing iframe sandbox blocks native form submission. Its
container test failed to save before Save was bound directly to the view model.
Save and Enter now dispatch VM actions without changing the shell's sandbox.
The real shell test also requires scrolling the host iframe into view before
interacting with its fixed dialog; no forced clicks or disabled TLS validation.

## Verified commands and boundaries

- `node --test tests/Calendar/Calendars.Ui.Tests/*.test.mjs`: 21 passed, including recovery
  when an unavailable proxy returns non-JSON (observed failing regression first).
- From `src/Platform/Shell`, Playwright CLI with
  `../../tests/Calendar/Calendars.Browser/playwright.config.ts`: stub-service management,
  error/retry/stale, filters, foreign dates, independent view and real cross-origin
  parent bridge tests. Eight tests; no skip conditions.
- `real.config.ts`: two real C# HTTP/SQLite browser workflows pass, covering
  generation/observations, lunar/custom previews, recurrence, all date presentations,
  working settings, shared catalogs, foreign time zones and headless calculation.
- `platform.config.ts`: real Chrome/trusted HTTPS/Podman lifecycle passes: install
  Calculator and calculate56, install Calendar on another origin, inspect declaration,
  invoke all nine commands, save a jurisdiction, stop Calendar and keep calculating,
  start the same container and read saved data, remove the active Calendar view,
  return home and keep calculating, then remove Calculator. Only unique run-owned
  containers/images/volumes are cleaned up. Existing certificate trust is unchanged.
- `dotnet test tests/Calendar/Calendars.Acceptance/Calendars.Acceptance.csproj`: 122 passed,
  zero failed/skipped. `PresentationSteps` delegates complete UI scenarios to named
  browser workflows, checks reporter counts and rejects skipped/flaky/error runs.
  Identical aggregate workflows run once per suite; overlapping Gherkin scenarios
  reuse that actual passing proof. This is orchestration, not a second fake UI.
- `Prepare-CalendarScenario.ps1 -ScenarioRoot artifacts/calendar-qa-prepared
  -ResourcePrefix myshell-calendar-qa-prepared`: succeeded and packaged both images.
  VS Code F5 keypress itself was not automated.

Successful screenshots and release/origin/acknowledgement evidence are under
`artifacts/myshell-calendar-*/`; browser traces/reporter JSON are under
`TestResults/2026-12-05/calendars-*`. These are ignored build/test artifacts.

## Remaining stage work

Fresh cleaner, architect, hardener and executable QA stages must pass before the
feature is complete. QA should rebuild the images from final source and automate
the preparation prerequisites; the coder platform run used the exercised prepared
release directory. Same-container persistence is verified; reinstall data
reattachment is not part of the contract.
