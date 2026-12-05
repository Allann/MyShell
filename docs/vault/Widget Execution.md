---
status: agreed
status_date: 2026-12-05
---
# Widget Execution

- Widgets execute separately from the shell and other widgets.
- Shell and widget callers reach them through connections.
- Use the same interface and behavior locally and remotely.
- The performance tradeoff of connection-based execution is accepted.
- Widgets can be updated independently.
- Agreed direction 2026-12-05: the runtime is a reconciler. A pure plan compares desired state (approved releases, catalog) with observed state (owned containers, probes); an executor applies it. ~~Evaluate `podman kube play` or Quadlet-style units as executor before building more.~~ Decided 2026-12-05: no spike. Use a direct Podman adapter behind a container-runtime port. Today's flow needs archive load and re-tag, a random published port read back, a per-container shell origin and fine-grained cleanup. Quadlet also needs systemd, which this Windows/WSL host doesn't reliably provide. A `kube play` adapter can replace the direct one later without touching `Plan`. See [[Prior Art]].
- Developed 2026-12-05, not yet wired in: `Reconciler.Plan` in `src/Runtime.Domain`.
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
    killed. The executor replaces `ReleaseMonitor` in alignment step 6.
- Developed 2026-12-05, no behaviour change: ports in `Runtime.Domain`
  (`IContainerRuntime`, `IWidgetProbe`, `IReleaseSource`, `IReleaseVerifier`,
  `IArtifactStaging`) with adapters in `src/Runtime.Infrastructure`:
  - the Podman CLI;
  - HTTP probing;
  - the approved folder;
  - SHA-256 verification (the seam for signed releases);
  - cache staging.

  Activation, health and removal orchestration is tested with fakes in
  `ContainerOrchestrationTests`, without Podman. Real-Podman tests remain at the
  adapter boundary.
- Known quirk, preserved: a release published without `image.tar` fails to install,
  and on the next scan it is also reported as "files missing; running widget
  retained", although nothing is running. Changing the message needs a decision.
- Agreed starting shape: an application container holds backend, built web assets, and data-access code.
- ~~Runtime selection, mandatory hosting policy, and containment controls remain open.~~ Podman selected for the first shell scenario; mandatory hosting policy and containment controls remain open. Direct-process development hosting through Aspire is deferred in [[Development Workflow]].

[[Ecosystem Map]] · [[Widget Connections]] · [[Container Hosting]] · [[Compilation and Updates]]
