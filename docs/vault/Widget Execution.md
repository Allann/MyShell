---
status: agreed
status_date: 2026-12-06
---
# Widget Execution

- Widgets execute separately from the shell and other widgets.
- Shell and widget callers reach them through connections.
- Use the same interface and behavior locally and remotely.
- The performance tradeoff of connection-based execution is accepted.
- Widgets can be updated independently.
- Agreed direction 2026-12-05: the runtime is a reconciler. A pure plan compares desired state (approved releases, catalog) with observed state (owned containers, probes); an executor applies it. ~~Evaluate `podman kube play` or Quadlet-style units as executor before building more.~~ Decided 2026-12-05: no spike. Use a direct Podman adapter behind a container-runtime port. Today's flow needs archive load and re-tag, a random published port read back, a per-container shell origin and fine-grained cleanup. Quadlet also needs systemd, which this Windows/WSL host doesn't reliably provide. A `kube play` adapter can replace the direct one later without touching `Plan`. See [[Prior Art]].
- Developed 2026-12-05: `Reconciler.Plan` in `src/Runtime/Runtime.Domain`. ~~Not yet wired in.~~ Wired in 2026-12-05 by the executor below.
  - It reproduces only today's folder rules:
    - withdraw folders that disappeared, and mark their widgets removing;
    - wait while a folder's cleanup runs;
    - install complete new releases, and never reinstall a tracked one;
    - report missing files once, and keep the running widget;
    - probe serving widgets.
  - Desired state is the approved-folder scan. Observed state is the runtime's
    tracking plus its widgets. The catalog and owned-container observation join with
    restart reconciliation, which has its own acceptance scenarios.
  - Example and CsCheck property tests cover it; 6 hand-made mutants were all
    killed. ~~The executor replaces `ReleaseMonitor` in alignment step 6.~~ Done 2026-12-05.
- Developed 2026-12-05, no behaviour change: ports in `Runtime.Domain`
  (`IContainerRuntime`, `IWidgetProbe`, `IReleaseSource`, `IReleaseVerifier`,
  ~~`IArtifactStaging`~~ `IReleaseCache`, `IInstallationCatalog`) with adapters in
  `src/Runtime/Runtime.Infrastructure`:
  - the Podman CLI, including ownership labels, inspect and labelled listing;
  - HTTP probing;
  - the approved folder;
  - SHA-256 verification (the seam for signed releases);
  - ~~cache staging~~ a durable per-installation release cache (archive plus
    declaration, kept until uninstall);
  - the SQLite installation catalog (see [[Widget Distribution]]).

  Activation, health and removal orchestration is tested with fakes in
  `ContainerOrchestrationTests`, without Podman. Real-Podman tests remain at the
  adapter boundary.
- Developed 2026-12-05: the executor `RuntimeAgent` replaces `ReleaseMonitor`.
  - Each tick applies `Plan` to the approved folder. Installation allocates an
    opaque installation id, caches and re-verifies the release, records it, then
    activates it.
  - Start-up reconciliation runs in this order:
    1. remove orphan containers labelled with this runtime's identity;
    2. uninstall installations whose approved folder is gone, or whose uninstall was
       interrupted;
    3. adopt an existing owned container without restarting it (a stopped one stays
       unavailable);
    4. recreate a missing container only from a cache that matches the installation
       and passes SHA-256; otherwise fail visibly, without retrying;
    5. fail an installation whose stored container name belongs to a container
       without this runtime's label, and leave that container untouched.
  - If start-up reconciliation cannot finish, for example because Podman refuses
    connections, the failure is logged and retried at the next trigger (a folder
    notification or the 5 s rescan). The runtime keeps serving, and nothing is
    planned until reconciliation succeeds, so no release is installed twice.
    Fixed 2026-12-06 in step 8: before this, the failure stopped the runtime host,
    a regression from `ReleaseMonitor`, which survived Podman outages.
  - Ownership is proved only by the `io.myshell.runtime` label, never by a name.
  - RH05–RH09 (16 Reqnroll scenarios) pass against real SQLite, real folders and a
    simulated container runtime. Three hand-made mutants (adopt unowned, skip cache
    verify, remove all owned) were each killed.
  - ~~Still open: duplicate widget ids across two folders (AC-20).~~ Developed
    2026-12-06; see below. ~~The push change feed and filesystem notifications
    (step 7).~~ Developed 2026-12-05; see below.
- Developed 2026-12-06: identity, rejection and lost outcomes (RH01–RH04, RH13–RH15,
  RH17 history, RH18 bound in Reqnroll).
  - Each widget id has one owning release folder, claimed atomically after
    validation. A second release with that id, published later or in the same scan,
    is rejected with a "Duplicate widget identity" interaction. The installed
    widget's entry, container and origin are left unchanged. The claim ends when the
    owning folder's installation fails or its cleanup completes.
  - A rejected release (failed validation or activation, or a duplicate id) is
    recorded in the catalog's `rejections` table with its diagnosis. After a
    restart it is shown as failed again and not reattempted, until its folder is
    removed. Before this, a restart retried it.
  - A failure reported under a folder name never replaces another folder's widget
    entry; it is logged instead.
  - An expired 50 s activation deadline now says "Widget did not become ready within
    50 s of activation" instead of "A task was canceled". Deadlines and readiness
    polling use the injected `TimeProvider`.
  - A container start that completes after its release was withdrawn is cleaned
    up and never reported as "Container started".
  - A capability call whose caller leaves after dispatch is logged as outcome
    unknown, as a relay timeout already was.
- Developed 2026-12-05 (step 7): when the agent works, and how much at once.
  - `RuntimeLoop` ticks after a folder notification settles (250 ms, coalescing
    further notifications) or after the 5 s safety rescan, whichever comes first.
    It uses `TimeProvider`. `FolderReleaseSource.Watch` uses a recursive
    `FileSystemWatcher`; lost notifications are recovered by the rescan (RH10).
  - `RuntimeLimits` default to 4 install/recreate jobs and 4 health probes in
    flight; further work waits for a slot. A health cycle runs in the background,
    and a cycle still running is not stacked, so a slow probe or a slow activation
    never delays discovery or removal (RH12).
  - The registry change feed is described in [[Shell Contributions]] terms in the
    feature spec: each subscriber gets a capacity-1 latest-revision channel (RH11).
- Known quirk, preserved: a release published without `image.tar` fails to install,
  and on the next scan it is also reported as "files missing; running widget
  retained", although nothing is running. Changing the message needs a decision.
- Agreed starting shape: an application container holds backend, built web assets, and data-access code.
- ~~Runtime selection, mandatory hosting policy, and containment controls remain open.~~ Podman selected for the first shell scenario; mandatory hosting policy and containment controls remain open. Direct-process development hosting through Aspire is deferred in [[Development Workflow]].

[[Ecosystem Map]] · [[Widget Connections]] · [[Container Hosting]] · [[Compilation and Updates]]
