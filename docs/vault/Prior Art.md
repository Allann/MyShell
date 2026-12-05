---
status: agreed
status_date: 2026-12-05
---
# Prior Art

Agreed 2026-12-05: adopt proven patterns instead of redesigning them. What is
unique to this project is the runtime agent and its glue. Each pattern below is an
agreed direction; the behaviour still needs its own feature agreement before
implementation. [Full review](../reviews/prior-art-review.md).

| Adopted pattern | Source | Canonical note |
| --- | --- | --- |
| Context objects and channels | FDC3 | [[Shared Context]] |
| Intents and app directory | FDC3 | [[Widget Cooperation]] |
| Composition by consuming capabilities plus a declared dependency | VS Code, OSGi | [[Widget Composition]] |
| Activation events; stopped-but-startable state | VS Code | [[Widget Availability]] |
| When-clause enablement; host-compatibility and dependency fields | VS Code, Obsidian, OSGi | [[Shell Contributions]] |
| Widget SDK over `postMessage`; injected theme | Teams/Office, VS Code webviews | [[Third-Party Widgets]] · [[Widget Presentations]] |
| Identity at the ingress proxy | Home Assistant ingress, Teams SSO | [[Security and Isolation]] |
| Signed releases checked against an admin key | VSIX signing, cosign | [[Widget Distribution]] |
| Placement field (where a widget may run) | VS Code `extensionKind` | [[Local and Shared Hosting]] |
| Runtime as a reconciler (desired vs observed) | HA Supervisor, Kubernetes | [[Widget Execution]] |
| CloudEvents envelope; AsyncAPI contracts | CNCF, AsyncAPI | [[Events and Commands]] |

Not adopted:
- **Theia as a host:** its extensions run in-process, not in containers.
- **Micro-frontends:** they break origin isolation.
- **OpenFin/io.Connect products:** use the FDC3 standard instead.

Implementation alignment: [refactor prompt](../prompts/prior-art-alignment-refactor.md).

[[Ecosystem Map]] · [[Previous Projects]] · [[Architecture Direction]]
