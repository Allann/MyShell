# Prior-art review: shells with independently deployed widgets

Reviewed: 5 December 2026. The owner agreed with the assessment on the same day.
Summary and adopted directions: [Prior Art](../vault/Prior%20Art.md).

## Scope and limits

This compares the vault as it stood on 2026-12-05 with established shell and
plugin systems. It draws on general knowledge of those systems. No external
product was installed, run or source-reviewed, and their documentation was not
re-fetched. Treat the product facts as starting points to verify when each
feature is specified. The review does not select products; it identifies
patterns to adopt.

## Verdict

The early borrowings were sound:
- a contribution manifest modelled on VS Code;
- each widget UI on its own origin;
- a shell that survives widget failure;
- admin-approved distribution.

The gaps were in areas still open, where no reference had been consulted.

No single product matches this architecture: a container per widget, an
iframe-based web shell, durable events, and local plus shared hosting. Three
systems together cover most of it:

| Reference | Overlap |
| --- | --- |
| FDC3 standard (OpenFin, io.Connect) | Separately deployed web apps in one shell, sharing context and actions: Shared Context and Widget Cooperation. |
| Home Assistant Supervisor add-ons (also Umbrel, CasaOS) | A container per add-on, an add-on store, a supervisor and an ingress proxy that serves add-on UIs: the runtime agent, release folder and YARP. |
| VS Code and Eclipse Theia | Contribution points, when-clauses, activation, dependencies and local/remote extension kinds: Shell Contributions and hosting placement. Theia is web-first with Electron later. |

## Gaps and the prior art that answers them

1. **Shared context and cooperation.** FDC3 has typed context objects broadcast
   on channels, and intents: a named action (e.g. `ViewChart`) that the shell
   resolves to a capable installed app. Its App Directory is the manifest
   registry. Intents decouple the requester from the widget that handles it.
2. **Lifecycle.** VS Code activation events (`onCommand`, `onView`) start an
   extension only when it is needed. Auto-starting every installed widget costs
   resources, and it hides the difference between *stopped but startable* and
   *unavailable*. Starting on demand is not queuing work.
3. **Conditional enablement.** VS Code `when` clauses over context keys enable a
   contribution based on selection, focus or capability presence, not only on
   availability.
4. **Dependencies and versions.** Host-compatibility fields (`engines.vscode`,
   Obsidian `minAppVersion`), declared dependency ranges (`extensionDependencies`,
   OSGi `Import-Package`), and OSGi dynamic services for dependents that track a
   provider coming and going.
5. **Composition.** Systems consistently compose by *consuming* capabilities
   behind a declared dependency. Bundling is only a distribution convenience
   (`extensionPack`, Eclipse features).
6. **Host API for widgets.** Most of a platform's value is the API the host
   offers: views, notifications, input, settings, secrets, identity, theme.
   Teams tabs and Office add-ins are the closest analogue: iframe web apps on
   their own origins, with a small JS SDK over `postMessage`.
7. **Identity across origins.** Home Assistant ingress authenticates once at the
   proxy and forwards identity. Teams SSO has its SDK hand a token to the frame.
   Either avoids a separate login per widget origin.
8. **Release integrity.** A SHA-256 value stored beside the archive detects only
   corruption, because anyone who can write to the folder can replace both.
   Signatures (VSIX signing; cosign/Sigstore for OCI images) verified against an
   admin key make approval checkable.
9. **Local versus shared placement.** VS Code Remote's
   `extensionKind: ["ui" | "workspace"]` lets a manifest declare where a
   component may run; the host decides where it does run.
10. **The runtime agent is a reconciler.** A durable catalog, a comparison of
    desired and actual state, image import, health checks and restart are
    control-loop work. Model the runtime as desired state versus observed state.
    Check whether `podman kube play` or Quadlet-style declarative units can do
    the execution, with the agent translating releases into desired state.
11. **Smaller items.**
    - CloudEvents as the event envelope and AsyncAPI for event contracts.
    - Shell-injected CSS variables for widget theming (VS Code webviews).
    - Per-widget crash and restart counters in developer tools.

## Build versus adopt

| Candidate | Assessment |
| --- | --- |
| Eclipse Theia | Strong shell reference. Extensions run in its own JS/Node process, not containers, which conflicts with process isolation and language neutrality. Borrow its patterns. |
| OpenFin / io.Connect | Commercial and centred on the desktop. Adopt the FDC3 standard, not the product. |
| Home Assistant Supervisor | The right shape for a different domain. Borrow the supervisor, ingress and add-on manifest patterns. |
| Micro-frontends (Module Federation, single-spa) | Load widget code into the shell's origin, which contradicts origin isolation. Do not adopt. |

What is unique to this project is the runtime agent and its glue. Context,
intents, the manifest, enablement, the SDK, signing and the event envelope can
all be adopted as standards or patterns.

## Priorities

1. FDC3 contexts, intents and app directory as the model for sharing and cooperation.
2. Activation events and a stopped-but-startable lifecycle state.
3. A small widget SDK (identity, theme, notifications, settings, intents), plus
   signed releases.

Implementation follow-up:
[prior-art alignment refactor prompt](../prompts/prior-art-alignment-refactor.md).
