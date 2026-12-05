---
status: discussed
status_date: 2026-12-05
---
# Browser Shell

Agreed 2026-12-05: web shell first in a browser, then an Electron wrapper as the next slice. ~~Browser access and desktop packaging remain undecided.~~

## Fit

- A web shell can render declared contributions and embed widget UIs as separate-origin frames.
- Widget backends and containers run outside the browser sandbox.
- Host-side runtime services manage discovery, lifecycle, event delivery, and approved installations.
- A browser-only client can use remote widgets without installing a local container runtime.
- Closing the browser need not stop widgets or event consumption; host-side lifetime policy remains open.

## Device access tradeoffs

| Need | Browser shell implication |
| --- | --- |
| Forms, calendar views, organisation trees | Natural web UI capabilities. |
| User-selected file import/export | Browser APIs support user-mediated access; browser support and permissions vary. |
| Silent folder polling and image installation | Requires a host-side process with access to that folder. |
| Starting/stopping local containers or native programs | Requires a trusted local runtime/agent. |
| Windows-specific integration or specialist devices | Requires a suitable browser API or a scoped host-side adapter. |
| Continuous background processing | Belongs in widget/runtime processes rather than the browser tab. |

Browser file access does not provide arbitrary silent filesystem authority.
A server backend sees its own files and mounts, not the browser user's device.
A PWA installation does not grant unrestricted native access.
[Browser file access](https://developer.mozilla.org/en-US/docs/Web/API/File_System_API).

## Deployment options

| Shape | Advantage | Cost |
| --- | --- | --- |
| Browser + remote runtime/widgets | No local widget-host installation. | Remote connectivity and hosting required. |
| Browser + local runtime/widgets | Local operation with web presentation. | Runtime installation, local endpoint security, and container environment. |
| Browser + local and remote runtimes | Fits both agreed hosting modes. | More discovery, identity, and connectivity cases. |
| Desktop wrapper around web presentation | More direct device integration and controlled browser engine. | Desktop packaging, updates, and privileged bridge maintenance. |

## Connection and security considerations

- A local agent should expose narrow authorized operations, not arbitrary shell commands or a container socket.
- Localhost alone does not establish trust; authenticate callers and validate allowed origins.
- Public/remote pages reaching local endpoints can encounter browser local-network permissions and cross-origin restrictions.
- Plan HTTPS, frame embedding, authentication, and separate widget origins together.
- gRPC browser limitations still apply; choose gRPC-Web, JSON transcoding, or a bridge where needed.
- Do not grant a widget frame the shell's host-management authority by default.

[Chrome local-network access](https://developer.chrome.com/docs/modern-web-guidance/guides/security/local-network-access),
[gRPC browser access](https://learn.microsoft.com/en-us/aspnet/core/grpc/browser),
[browser frames](https://developer.mozilla.org/en-US/docs/Web/HTML/Reference/Elements/iframe).

## Local widget origins and HTTPS

- An origin is scheme, hostname, and port; different URL paths alone do not isolate widgets.
- Hostname option: `https://calendar.localhost:7443` and `https://org.localhost:7443`, with hostname-based routing.
- Port option: `https://localhost:7443` and `https://localhost:7444`, with a distinct endpoint per widget.
- The shell also has a separate origin. Origin isolation does not replace authentication or browser-frame restrictions.
- For the intended HTTPS shell/widget deployment, provision browser-trusted local HTTPS certificates covering the selected hostnames.
- Define certificate provisioning, renewal, private-key ownership, and hostname/port allocation; containers alone do not solve these.
- Do not depend on browser-specific loopback/mixed-content exceptions or certificate-warning bypasses.
- A remote shell embedding local widgets must also account for Chrome's local-network permission prompt and denial behavior.

[Origin definition](https://developer.mozilla.org/en-US/docs/Web/Security/Defenses/Same-origin_policy),
[mixed-content rules](https://developer.mozilla.org/en-US/docs/Web/Security/Defenses/Mixed_content),
[Chrome local-network access](https://developer.chrome.com/docs/modern-web-guidance/guides/security/local-network-access).

## Browser-to-runtime connectivity test scope

~~Status: planned scope only; not executed.~~ Local Chrome/HTTPS slice passed on
2026-12-05; see [[Browser Runtime Spike Usage]]. Public-origin permission checks
also pass in [[Validation Spike Usage]].

| Deployment | Verify |
| --- | --- |
| Local HTTPS shell + local widgets | Passed in Chrome: hostname routing, existing trusted development certificate, separate origins, embedding, authenticated lifecycle calls, and frame isolation. |
| Public HTTPS origin + local widgets | Passed with a locally injected shell bundle: Chrome local-network permission denied, allowed, and revoked; usable failure feedback and actual local widget frames. A production remote shell is not deployed. |

The proof uses one loopback HTTPS port, `shell.dev.localhost`, `calendar.dev.localhost`,
and `org.dev.localhost`, with YARP routing and one existing trusted ASP.NET
development certificate. It does not add certificates or modify trust.
Widget DOM access and cross-origin runtime
control are blocked; lifecycle requests also have bearer/origin/host guards.
Production certificate provisioning, other supported browsers, explicit
untrusted-certificate UX and native permission-prompt interaction remain open.
The permission-state decisions in the public-origin proof use Chrome's test API.

## Proposed direction

Browser-first presentation, with runtime services on machines hosting widgets.
Add narrow local capabilities only where a concrete requirement justifies them.
~~Retain desktop packaging as an option without making it the foundation.~~
Agreed 2026-12-05: build the web shell browser-first, then wrap that same shell in
Electron as the next slice. The web shell stays the foundation; Electron adds a window.

## Initial device-access scope

Agreed starting scope, 2026-12-05: no device integration beyond hosting local
widgets and installing approved releases. The first proof targets browser,
runtime agent, and widgets.

- Defer scanners, specialist printing, document-folder watching, native notifications, and shell launch-at-login features.
- Approved release-folder monitoring remains in scope for the runtime agent.
- Add later device needs as narrow runtime capabilities; they do not automatically require a desktop wrapper.
- No general-purpose device bridge is needed initially.
- The browser-to-runtime interface still needs authentication and authorization for lifecycle operations; it must not expose arbitrary process or container control.
- Agent startup/lifetime policy remains separate from desktop shell launch-at-login features.

~~Open first: does initial usage need additional device integration?~~ Resolved:
no, not initially. ~~Browser/desktop selection remains open with a browser-first
preference.~~ Superseded by the agreed browser-then-Electron sequencing above. ~~No browser/runtime connectivity has been tested.~~ The local
Chrome/HTTPS proof now passes; production and remote deployment remain open.

[[Shell]] · [[Shell Contributions]] · [[Local and Shared Hosting]] · [[Widget Distribution]] · [[Security and Isolation]]
