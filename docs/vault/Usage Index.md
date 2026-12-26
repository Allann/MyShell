---
status: developed
status_date: 2026-12-09
---
# Usage Index

- [[Default Scenario Usage]] — one F5 runs the shell with Calculator, Calendar, Organisation, People and Leave installed (Leave from 2026-12-19); unchanged widgets keep their data (2026-12-11); check in Chrome pending.
- [[Authentication Usage]] — who the runtime says is using a widget; the local owner on a personal PC (slice 1), Keycloak sign-in with passkeys on a shared installation (slice 2), and linking logins to people and who may change what (slice 3), all 2026-12-24.
- [[Shell Usage]] — first real shell scenario; install → calculate → bridge Clear → uninstall verified end to end.
- [[Spatial Workspace Usage]] — the spatial layout for ultrawide and multi-monitor setups, with saved places per display setup (2026-12-10); automated checks pass, manual checks on the owner's setups pending.
- [[Widget SDK]] — what the shared bridge package owns and how widgets bundle it.
- [[Widget Data Inspection]] — find an installed widget's container and copy its SQLite database out to read (2026-12-12).
- [[Calendar Usage]] — standalone Calendar management, calculation and calendar retirement; integration verification in progress.
- [[Events Usage]] — Calendar → Organisation and People ↔ Organisation event delivery through the runtime's broker, with paged snapshots; end-to-end tests pass (2026-12-12), check inside the shell pending.
- [[Organisation Usage]] — effective-dated organisation structure, with people from People (People slice 2, 2026-12-12); automated and end-to-end checks pass, check inside the shell pending.
- [[Leave Usage]] — Leave, following People and Organisation (slice 2a, 2026-12-25) and Calendar's working days (slice 2b, 2026-12-26): leave types, ledgers and accrual, requests, approvals and who's away, with the sample (2026-12-19); automated checks pass and it runs in the Default scenario; check inside the shell in Chrome pending.
- [[People Usage]] — People: records, employment, requests, visibility by viewer and published facts (slice 1), following Organisation's reporting lines and HR (slice 2, 2026-12-12); automated and end-to-end checks pass; check inside the shell in Chrome pending.
- [[Podman Spike Usage]] — native per-user feasibility harness.
- [[Browser Runtime Spike Usage]] — verified local HTTPS browser/runtime slice.
- [[Validation Spike Usage]] — verified events, approved releases, direct gRPC and public-origin browser permissions.
- [[Spike Evidence Review]] — corrected claims, partial criteria and dated evidence.

[[Ecosystem Map]] · [[Development Workflow]]
