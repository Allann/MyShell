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
- Agreed direction 2026-12-05: the runtime is a reconciler. A pure plan compares desired state (approved releases, catalog) with observed state (owned containers, probes); an executor applies it. Evaluate `podman kube play` or Quadlet-style units as executor before building more. See [[Prior Art]].
- Agreed starting shape: an application container holds backend, built web assets, and data-access code.
- ~~Runtime selection, mandatory hosting policy, and containment controls remain open.~~ Podman selected for the first shell scenario; mandatory hosting policy and containment controls remain open. Direct-process development hosting through Aspire is deferred in [[Development Workflow]].

[[Ecosystem Map]] · [[Widget Connections]] · [[Container Hosting]] · [[Compilation and Updates]]
