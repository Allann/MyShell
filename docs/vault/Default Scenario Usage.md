---
status: in-progress
status_date: 2026-12-26
---
# Default Scenario Usage

The [Default scenario](../features/default-scenario.md) runs one shell with every product widget installed: Calculator, Calendar, Organisation, People and Leave.
It lets you use the widgets together, as the [[Project Goal]] intends.

Automated checks pass, and the flow below has been run against the real runtime and Podman through the shell's ingress.
It hasn't yet been looked at in Chrome.
Leave joined on 2026-12-19; the runtime installed all five widgets and every sample loaded through the ingress.

## Start it

Prerequisites are as in [[Shell Usage]].
In VS Code choose **Run and Debug → Default scenario**, then press F5.
Or prepare it from the repository root and start the runtime yourself:

```powershell
powershell.exe -NoProfile -ExecutionPolicy Bypass -File scripts/Prepare-DefaultScenario.ps1
```

Preparation builds the shell and every widget into `artifacts/default-scenario` and approves them all, so the runtime installs them when it starts.
There's nothing to copy by hand.

Stop the runtime before preparing again.
The script refuses while a runtime from this workspace is running.
It checks only once, when it starts, so don't run it by hand while an F5 is starting.

## What a new F5 keeps

Each approved folder is named after the widget's build: `people-<build id>`.
The build id is a digest of the published files and the Containerfile, and ignores timestamps.
- **Unchanged widget:** keeps its folder.
  The runtime resumes it, and its data is kept.
- **Changed widget:** gets a new folder and the old one is removed.
  The runtime uninstalls it and installs it afresh, so **its data starts empty**.
  Reload the sample from the widget's developer tools.

~~**Known fault, found 2026-12-25, not fixed:** every commit counts as a change to every widget, because .NET stamps the commit id into the published files.~~
Fixed 2026-12-25: `Directory.Build.props` keeps the commit id out of the build, so committing no longer empties any widget.
Changing a widget's code, or shared code it uses, still does.

Data isn't upgraded in place.
That would need runtime support that doesn't exist yet.

A reset widget's earlier events stay in the broker.
~~For example, after Calendar is reinstalled, Organisation may still list a calendar from the earlier installation.~~
Since 2026-12-26 Organisation and Leave notice that Calendar was reset and copy it again (see [[Events Usage]]).
After People or Organisation is reset, the widgets following them can still show data from the earlier installation.

## After a reboot

A reboot stops every widget container, and the runtime leaves a stopped container stopped (see [[Shell Usage]]).
Since 2026-12-26 preparation starts this scenario's stopped widget containers, so F5 brings the widgets back with their data.
A widget you stopped on purpose comes back too.
If one can't be started, preparation prints `Could not start <container>` and that widget shows as unavailable.

To start them while the runtime is already running, from the repository root:

```powershell
powershell.exe -NoProfile -ExecutionPolicy Bypass -File scripts/Start-ScenarioContainers.ps1 -Podman podman.exe -Connection myshell-spike -ResourcePrefix myshell-default
```

The debugger may print `has no published port … yet` exceptions while a widget's container is stopped.
The runtime handles them; they mean the widget is unavailable, not that the runtime failed.

## Sample data

Each sample is loaded from its widget's developer tools:
- **Calendar:** Australian holidays (see [[Calendar Usage]]).
- **People:** the sample people (see [[People Usage]]).
  Load this before Organisation's.
- **Organisation:** the sample organisation (see [[Organisation Usage]]).
- **Leave:** the sample leave (see [[Leave Usage]]).
  ~~Until Leave's slice 2 it seeds its own copies of the people, units and holidays, so the order doesn't matter.~~
  Since 2026-12-25 Leave follows People and Organisation, so load it last: it adds opening balances for the sample people it knows.

People and Organisation follow each other over the broker (see [[Events Usage]]).
With People's sample loaded first, Organisation's sample places People's own people and adds none, so both show one sample company.
A sample never writes to a copy that the other widget already feeds.

## Other scenarios

The **Events scenario** launch entry stays, for watching Organisation catch up from Calendar's snapshot when installed after it (see [[Events Usage]]).
The other `Prepare-*Scenario.ps1` scripts still run on their own; QA packaging uses them.

## If a widget is stuck as a duplicate

If an approved folder changes while the runtime runs, the runtime can reject the new folder as a duplicate widget identity, and the rejection survives restarts.
To clear it, remove that approved folder while the runtime runs, or start the runtime once without it, then F5 again.

[[Usage Index]] · [[Shell Usage]]
