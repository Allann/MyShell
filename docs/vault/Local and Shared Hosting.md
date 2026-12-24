---
status: discussed
status_date: 2026-12-05
---
# Local and Shared Hosting

- Support personal local use and shared server use.
- Developed 2026-12-24: the runtime has a local mode (one PC, loopback only) and a shared mode (network address, own certificate, Keycloak sign-in). See [[Authentication Usage]].
- Local PCs can connect to shared widgets.
- Backends can run on a local PC or an on-premises server.
- Backends must be completely testable without a UI.
- Local and remote widgets expose the same interface and behavior.
- Initial target: Windows, with Linux containers supported locally.
- ~~Open: instance ownership and placement.~~ Agreed direction 2026-12-05: a manifest placement field declares where a widget may run (VS Code `extensionKind`); the host decides where it does. See [[Prior Art]]. Instance ownership remains open.
- Offline replication and synchronisation have not been agreed.

[[Ecosystem Map]] · [[Widgets]] · [[Widget Execution]] · [[Container Hosting]] · [[Technology Direction]]
