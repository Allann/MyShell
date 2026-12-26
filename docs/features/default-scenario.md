# Default development scenario

Status: Agreed, 2026-12-11. Developed 2026-12-11: automated checks pass and the flow was run against the real runtime; a look in Chrome is pending.

## Problem and outcome

Each widget has its own development scenario: first shell, Calendar, Organisation and Events, with People's script not yet wired to VS Code.
Each scenario has its own approved folder, cache and Podman resource prefix, so its own containers and data, and every new widget adds a script and a launch entry.
Releases are copied into `approved/` by hand.
A single Default scenario that runs every product widget together lets the owner use the ecosystem as a whole, which the [Project Goal](../vault/Project%20Goal.md) is about: independently installed widgets cooperating in one shell.

## Agreed scope

Decided 2026-12-11 ("yes, as recommended"):
- One **Default scenario** launch entry and one `scripts/Prepare-DefaultScenario.ps1`, rooted at `artifacts/default-scenario`.
- It builds releases for every product widget: Calculator, Calendar, Organisation and People.
- It places each release in both `releases/` and `approved/`, so the runtime installs them all on start (the runtime reconciles with the approved folder on start).
- It reuses the per-widget preparation scripts with `-SkipShell`; Calendar's script gains that switch.
- Focused scenarios remain for checks that need to watch an install happen, such as Events' install order.

Decided 2026-12-11 ("yes, as recommended"):
- Every `Prepare-*Scenario.ps1` script stays: QA packaging (`Test-*Qa.ps1 -Package`), `StartupConfigurationTests` and the Default scenario use them.
- Launch entries: **Default scenario** and **Events scenario** only. The Events entry stays to watch Organisation bootstrap from Calendar's snapshot when installed after it.
- The **Calendar and calculator scenario** and **Organisation scenario** launch entries are removed; no People entry is added.
- The Calendar, Organisation and People usage guides point to the Default scenario; [Shell Usage](../vault/Shell%20Usage.md)'s reference to a "First shell scenario" launch entry, which does not exist, is corrected to point there, with the first-shell script still available on its own.

Decided 2026-12-11 ("yes, proceed"):
- Preparing again resets rather than upgrades: a rebuilt widget is uninstalled and installed afresh, its data starts empty, and samples are reloaded with the widget's developer-only command.
- The runtime is not changed. In-place upgrades and named data volumes are runtime features for their own specifications.
- ~~The script replaces each approved folder while the runtime is stopped, so the runtime uninstalls and reinstalls it at start.~~ Does not work (2026-12-11): at start the runtime uninstalls only installations whose folder is *missing*, and keeps tracking, and resumes from cache, any folder present at start, whatever its contents (`RuntimeAgent.Start`, `Reconciler.Plan`).

Facts found 2026-12-11:
- A release published under a **new** approved folder name, with the old folder gone, is picked up at start without runtime changes: the old installation is uninstalled in `Start`, then the first scan installs the new folder.
- The launch entry's pre-launch task prepares the scenario on **every** F5, so the preparation script runs before every debugging session.
- Widget data lives in each container's anonymous `/data` volume (`VOLUME /data`; `podman run` mounts no named volume), so it is lost when the installation is removed.

Decided 2026-12-11 ("yes, as recommended"):
- Only widgets whose build changed are reset: an unchanged widget keeps its approved folder, is resumed and keeps its data; a changed widget gets a new folder, the old one is removed, and the runtime reinstalls it at start.
- ~~Each approved folder is named `<release>-<image id, first 12 hex>`.~~ Corrected 2026-12-11 during implementation, keeping the decision's intent: Podman image ids are not stable for unchanged code (see Verification), so each folder is named `<release>-<build id, first 12 hex>`, where the build id is a SHA-256 of the image's inputs, the published folder's file paths and contents plus the Containerfile, ignoring timestamps (`scripts/Get-BuildId.ps1`). A changed base image is not detected; it is picked up when the widget next changes.

Decided 2026-12-26 ("yes, make F5 start the stopped widget containers"):
- Preparation starts this scenario's stopped widget containers, because a reboot stops them all and the runtime leaves a stopped container stopped.
- The runtime's rule is unchanged.
  Accepted consequence: a widget stopped on purpose also comes back on the next F5.

Open questions: none. Criteria and test boundaries confirmed 2026-12-11 ("yes, confirmed").

## Acceptance criteria (agreed 2026-12-11)

- **AC-1 Launch.** VS Code offers **Default scenario** and **Events scenario (Calendar and Organisation)** only. Default runs a `prepare-default-scenario` task, then the runtime with `artifacts/default-scenario/debug.env`.
- **AC-2 Releases.** `Prepare-DefaultScenario.ps1` prepares the shell once (first-shell script, resource prefix `myshell-default`), then Calendar, Organisation and People with `-SkipShell`, giving releases for Calculator, Calendar, Organisation and People in `releases/`. Calendar's script gains `-SkipShell`; without it every script behaves as before.
  Extended 2026-12-19 by the [Leave](leave-widget.md) specification, which agreed Leave is checked in the Default scenario: the script also prepares Leave with `-SkipShell`, giving a `leave` release too. Prepared and started 2026-12-19 (approved `leave-641052a5c992`): all five widgets ready, and the samples loaded through the ingress in the order Calendar, People, Organisation, Leave.
- **AC-3 Approval.** For each prepared release the script ensures exactly one `approved/<release>-<build id>` folder holding `image.tar`, then `release.json` last, so the runtime never sees a half-copied release. An unchanged release leaves its folder untouched; a changed one replaces the old `<release>-*` folder. Approved folders for other releases are left alone.
- **AC-4 Running runtime.** If a runtime started from this workspace is running, the script stops before changing anything and says to stop it first.
- **AC-5 In the shell.** After F5 the shell lists Calculator, Calendar, Organisation and People as ready, Organisation shows Calendar's calendars, and People's sample loads. A second F5 with no code change keeps People's and Organisation's data; after a People change, only People starts empty.
- **AC-6 Guides.** The Calendar, Organisation, People and Shell usage guides point to the Default scenario as described in the scope above.
- **AC-7 After a reboot** (added 2026-12-26). Preparation starts every stopped widget container of this scenario, keeping the container and so its data.
  It recognises them by the runtime's installation label together with the name `<resource prefix>-<installation id>`; any other container is left as it is.
  A container that can't be started gives a warning, and the others still start.

## Test boundaries (agreed 2026-12-11)

- AC-1 and AC-2 (script wiring): `StartupConfigurationTests` in `Runtime.Tests` reads `launch.json` and `tasks.json`, and checks the new script discovers Podman like the others.
- AC-3: the approval step is its own script, `scripts/Sync-ApprovedReleases.ps1 -Releases <dir> -Approved <dir>`, which reads each release's build id from a `build-id` file the preparation writes beside it (so the step needs no Podman); the build id comes from `scripts/Get-BuildId.ps1 -Published <dir> -Containerfile <file>`, tested the same way (repeatable, timestamps ignored, content, renames, additions and Containerfile changes detected), tested from `Runtime.Tests` by running Windows PowerShell against temporary folders with fake releases: first approval, unchanged, changed, other folders untouched, `release.json` written last.
- AC-4 and AC-5: manual check in Chrome, recorded under Verification with what was observed, including whether unchanged widgets keep their folders.
- AC-6: review of content and links.
- AC-7: starting is its own script, `scripts/Start-ScenarioContainers.ps1 -Podman <exe> -Connection <name> -ResourcePrefix <prefix>`, tested from `Runtime.Tests` against real Podman with containers under a unique prefix; `StartupConfigurationTests` checks the Default scenario calls it.

## Verification

2026-12-11, Windows 11, Podman connection `myshell-spike`:
- AC-1, AC-2 and AC-3: `Runtime.Tests` passes 66 of 66, including `ApprovedReleaseSyncTests` (5), `BuildIdTests` (5) and the new `StartupConfigurationTests` (5), each seen failing first. `RuntimeLoopTests.ANotificationTicksOnceAfterTheDebounceWithoutWaitingForTheInterval` failed once under load and passed on later runs; it is unrelated and unchanged.
- Found while packaging: `.containerignore` left `artifacts/people/` out of the build context, so People's image could not be built (slice 1's packaging had not been run). Fixed, with the regression test `EveryContainerfileCanCopyItsPublishedArtifacts`.
- Found while checking unchanged widgets: the shell's `npm run build` rebuilds the widget SDK every time, rewriting `dist/*.js` with new timestamps; widgets copy them and record them as `Last-Modified` in their static asset manifests, so every widget's publish output changed on every preparation. The SDK build is now incremental (`tsconfig.json` `incremental`, build info in `dist/`), with the regression test `reproducibleBuild.test.js`; the shell's unit suite, which includes it, passes 107 of 107.
- Image ids: with identical publish output, Podman reused its cache and kept the image id, but after the runtime had replaced installations it rebuilt the same inputs with new ids. Hence the build id (see the corrected decision).
- AC-4: with the runtime running, the script stopped with "The MyShell runtime is running (process …). Stop it, then prepare the Default scenario again." and the scenario's files were unchanged. Limit: the check is made once, at the start; an earlier manual run that overlapped an F5 preparation replaced Organisation's folder under the newly started runtime, which withdrew Organisation and rejected the new folder as a duplicate identity. Recovery: remove that approved folder while the runtime runs, or start it once without the folder, to clear the rejection.
- AC-5, checked through the shell ingress with the runtime started from `debug.env` as the launch entry does (not yet looked at in Chrome): all four widgets ready; Calendar's, Organisation's and People's samples loaded; Organisation listed Calendar's calendar. After stopping, preparing with no change (all four "Unchanged") and starting, People still had 29 visible people, Calendar 1 calendar and Organisation 11 units, all containers adopted. After a temporary People-only change, only People was replaced and started with 0 people; the others kept their data.
- Seen, outside this feature: after Calendar was reinstalled, a freshly installed Organisation also listed a calendar from Calendar's previous installation, apparently replayed from the broker's retained events. Resetting a publisher does not reset what it has published.
- Pending: AC-5 looked at in Chrome by the owner.

2026-12-25, fault against AC-5: every commit reset every widget, because .NET stamps the commit id into the published files.
- Fixed in `Directory.Build.props` (`IncludeSourceRevisionInInformationalVersion` and `EnableSourceLink` off), with the regression test `CommitIndependentBuildTests` seen failing first; `Runtime.Tests` passes 144 of 144.
- The fix changed every build id one last time.
  The owner's widget databases were copied out, the widgets reinstalled, and the databases put back with the widgets stopped.
  People, Organisation and Calendar then held exactly the same data as before, and preparing again reported all five "Unchanged".

2026-12-26, AC-7:
- Found when a reboot had stopped all five widget containers: F5 started the runtime, but every widget stayed unavailable.
- `ScenarioContainerStartTests` (5, real Podman) and the wiring test in `StartupConfigurationTests` pass; the tests for the new behaviour were seen failing first.
- `Runtime.Tests` passed 149 of 150 while other containers were being exercised alongside.
  The failure was `RuntimeLoopTests.ANotificationTicksOnceAfterTheDebounceWithoutWaitingForTheInterval`, the load-sensitive test noted above; its class passed when rerun alone.
- Widgets now start before the broker.
  Checked with a throwaway People container and broker: the widget stayed up without a broker and connected within 3 seconds of it starting.
- Pending: a full F5 after a reboot.

## Usage guide

[Default Scenario Usage](../vault/Default%20Scenario%20Usage.md).
