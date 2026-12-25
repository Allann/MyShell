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
- Developed 2026-12-25: widget frames may run scripts, use their own origin and submit forms (`allow-scripts allow-same-origin allow-forms`). Without `allow-forms`, the browser silently ignored **Save** in People, Leave and Organisation. Pop-ups, downloads, dialogs and navigating the shell stay blocked.
- Proposed: constrained containers without host administration access.
- Runtime restrictions can provide containment independently of deferred shell permission enforcement; see [[Container Hosting]].
- ~~Agreed: support potentially untrusted third-party widgets.~~ Superseded by the next line.
- Agreed: admin approval into the installation folder establishes trust; the shell does not vet widgets.
- Deferred: shell enforcement of declared permissions.
- Agreed direction 2026-12-05: authenticate once at the ingress proxy (YARP) and forward identity to widgets, or hand widgets a token through the SDK (Home Assistant ingress, Teams SSO). Required before shared on-premises hosting. See [[Prior Art]].
- Agreed 2026-12-24: the [authentication specification](../features/authentication.md) brings the decisions below together.
- Agreed direction 2026-12-24: people sign in through Keycloak, using OpenID Connect at the ingress proxy. ~~Not implemented yet.~~ Developed 2026-12-24 (slice 2); see [[Authentication Usage]].
- Agreed direction 2026-12-24: sign-in is passwordless, with passkeys preferred. MyShell stores no user passwords.
- Agreed direction 2026-12-24: only shared installations need Keycloak. A personal PC keeps the launch token, treats its holder as one named local owner and accepts connections only from that PC. Shared mode refuses to start without Keycloak configured. Both modes close the known gap below and forward the same identity header to widgets.
- Agreed direction 2026-12-24: enrolment is by invitation, with no public sign-up. An administrator adds the person in Keycloak, which emails a short-lived link to register a passkey. For a lost passkey, an administrator removes it and sends a new link; a second passkey is encouraged. Each shared installation therefore needs an email server. ~~Prove this flow in a spike first.~~ Spike skipped by the owner.
- Agreed direction 2026-12-24: HR confirms each login's link to a person. People lists unlinked logins with username and email, and may suggest an email match, but never links automatically. Links use Keycloak's permanent account id, not the username. People publishes confirmed links so Leave ~~can follow them~~ and Organisation follow them. Developed 2026-12-24.
- Agreed direction 2026-12-24: two platform levels, user and platform administrator, assigned in Keycloak. Every signed-in person can open every installed widget, and each widget enforces its own data rules. Only platform administrators see the developer tools and runtime log. The role grants no HR rights; the installing administrator's bootstrap HR rights ~~stay as they are~~ last until HR can sign in. On a personal PC the local owner is the administrator. Per-widget access is not included.
- Agreed direction 2026-12-24: a shared session ends after 30 minutes without activity or 10 hours at most. The runtime checks with Keycloak about every 5 minutes, and sign-out covers the shell, all widgets and Keycloak. The times are installation settings.
- Agreed direction 2026-12-24: everyone signed in may read Organisation and Calendar. HR changes Organisation (the installing administrator until someone ~~holds `HR`~~ who holds `HR` has a linked login, decided the same day); platform administrators change Calendar. Developed 2026-12-24 (slice 3).
- ~~Known gap, found in code 2026-12-24: widget origins are proxied without a credential check, and a client-supplied `X-MyShell-Subject` header is not removed. Shell commands also reach widgets without the header (`Containers.InvokeCapability`). People and Leave treat a request without that header as the installing administrator. Organisation and Calendar do not check the viewer at all, so anyone reaching Organisation can grant the `HR` designation. Do not hold real HR data on a shared backend until this is closed.~~ Closed for a personal PC 2026-12-24 by authentication slice 1: every way into a widget carries an identity the runtime verified; see [[Authentication Usage]].
- ~~Still open: Organisation and Calendar let anyone signed in make changes (slice 3), and there is no shared sign-in (slice 2). Do not hold real HR data on a shared backend until slice 3 is complete.~~ Closed 2026-12-24 by slices 2 and 3. Still to do before real HR data: the manual pass with a real passkey (see [[Authentication Usage]]).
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
