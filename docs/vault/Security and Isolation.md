---
status: discussed
status_date: 2026-12-05
---
# Security and Isolation

- Agreed priority: security, sandboxing, and safety are high.
- Separate processes support lifecycle and failure isolation; they do not alone restrict authority.
- Agreed: widgets declare required permissions (files, networking, secrets, actions) for admin review.
- Agreed: each widget's web UI runs on its own origin, isolated from the shell and other widgets.
- ~~Proposed~~ Agreed 2026-12-05 (needed for view-targeted commands): a narrow, authorized bridge between embedded pages and the shell. ~~Rules (origin checks, allowed messages, direction) are open.~~ Bridge behavior agreed below; implementation remains pending.
- Initial scope needs no general device bridge; browser-to-runtime lifecycle requests still need a narrow authenticated and authorized interface.
- Agreed 2026-12-05, first shell scenario: reuse the existing trusted ASP.NET development certificate covering `*.dev.localhost`, with session bearer authentication and host/origin guards. Tests must never modify certificate trust. Production identity and certificate provisioning remain deferred; this is agreed intent, not production implementation.
- Proposed: constrained containers without host administration access.
- Runtime restrictions can provide containment independently of deferred shell permission enforcement; see [[Container Hosting]].
- ~~Agreed: support potentially untrusted third-party widgets.~~ Superseded by the next line.
- Agreed: admin approval into the installation folder establishes trust; the shell does not vet widgets.
- Deferred: shell enforcement of declared permissions.
- Agreed direction 2026-12-05: authenticate once at the ingress proxy (YARP) and forward identity to widgets, or hand widgets a token through the SDK (Home Assistant ingress, Teams SSO). Required before shared on-premises hosting. See [[Prior Art]].
- Agreed direction 2026-12-05: signed releases; see [[Widget Distribution]].
- Open: whether containers are optional or required.

## Agreed view-command bridge

Agreed 2026-12-05 during [[First Shell Hardening]]:

- Shell-issued commands and acknowledgements only; page-initiated requests are deferred.
- Target the specific frame at its exact origin. Check both the sender window and origin on received messages; pages accept commands only from the shell.
- Reject commands not declared for the target view. Disable view commands when no matching view is open.
- Correlate acknowledgements with the dispatched command. A missing acknowledgement by its deadline means outcome unknown; never retry automatically.

These are agreed requirements, not verified bridge implementation. Command target
declarations are being settled in [[Shell Contributions]].

Local proof, 2026-12-05: Chrome enforces separate widget DOM/storage origins;
widget frames cannot control the runtime across origins. Runtime lifecycle calls
require a shell credential, host, and mutation origin. ~~Temporary HTTPS trust is
removed after the fixture.~~ The owner requested one trusted development
certificate; fixtures now reuse it and never change trust. Public-origin Chrome
permission enforcement also passes. This is not production identity or a complete security
assessment; see [[Browser Runtime Spike Usage]].

Sources: [webview security](https://code.visualstudio.com/api/extension-guides/webview#security),
[Docker security](https://docs.docker.com/engine/security/).

[[Ecosystem Map]] · [[Third-Party Widgets]] · [[Widget Execution]] · [[Widget Connections]] · [[Container Hosting]]
