---
status: discussed
status_date: 2026-12-05
---
# Technology Direction

- ~~No language, framework, or database has been selected.~~ Agreed 2026-12-05 for the first shell scenario: new `src/` and `tests/` projects; C#/.NET 10 with YARP for the runtime, TypeScript/React/Vite for the shell, and a C# calculator backend serving web assets in Podman. Use the pinned SDK and existing `myshell-spike` connection; production projects must not reference spike projects. Database selection remains open.
- Owner preference: C# backend; open to alternatives with clear benefits.
- Agreed: [[Backend Engineering Standards]].
- Agreed 2026-12-05: web shell first in a browser; Electron wrapper as the next slice. See [[Browser Shell]].
- Agreed initial scope: no extra device integration beyond local widget hosting and approved installation; see [[Browser Shell]].
- Agreed: separate widget processes with uniform local/remote interfaces.
- Agreed: widget-served web presentations and VS Code-inspired shell contributions.
- Target: Windows initially, plus local Linux containers.
- Candidate: gRPC; container sandboxing requires further exploration.
- Owner preference: evaluate Podman first; runtime selection depends on the [[Stack Validation POC]] feasibility gate.
- Native Podman 6.2.0 per-user gate passes; see [[Podman Spike Usage]]. Owner chose an existing-user agent for the initial spike; machine-wide service is deferred.
- Container packaging and persistence tradeoffs are assessed in [[Container Hosting]]; ~~no runtime selected~~ Podman selected for the first shell scenario.
- Agreed: the starting application-container shape in [[Container Hosting]].
- Proposed communication and runtime style: [[Architecture Direction]].
- ~~Proposed full stack, not selected: [[Stack Recommendation]].~~ First-slice stack selected above; remaining stack proposals stay open. See [[Stack Recommendation]].
- Stack review and proposed spike harness: [[Stack Validation POC]]; implementation scope remains unconfirmed.
- Security, sandboxing, and safety are high priorities.
- ~~Agreed: support potentially untrusted third-party widgets.~~ Superseded.
- Agreed: support independent contributors; admin-approved installed widgets are trusted.
- Establish widget concepts and interfaces first.
- Evaluate independent lifecycles, composition, and capability sharing.
- Require UI-independent backend testing and local/on-premises hosting.
- Require unattended widget distribution.
- Evaluate change speed and disruption during updates; see [[Compilation and Updates]].
- Blazor, MudBlazor, and MAUI are not project requirements.

[[Ecosystem Map]] · [[Technology Options]] · [[Previous Projects]] · [[Local and Shared Hosting]]
