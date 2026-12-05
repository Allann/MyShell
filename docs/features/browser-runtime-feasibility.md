# Browser/runtime feasibility

Status: In progress — 2026-12-05. Main paths verified; AC-6 request-abort propagation remains unverified.

## Agreed scope

The owner said “proceed” after the native Podman gate, authorizing the next
browser/runtime slice in the POC. Use the existing per-user identity, real Podman
containers, C# runtime, YARP, and a minimal TypeScript/React shell. Keep the public
test boundaries already recorded in Stack Validation POC: runtime lifecycle/
availability HTTP interfaces, widget HTTP interfaces, and real browser origins.

## Acceptance criteria

- AC-1: Runtime lifecycle and availability requests require the session bearer credential; state changes also require the shell origin. Unknown widgets cannot select arbitrary containers.
- AC-2: Two real widget pages embed at distinct HTTPS origins, separate from the shell, using ordinary browser certificate validation.
- AC-3: Starting/stopping a widget gates its fixed view and command controls while its peer remains usable. Widget-declared contributions are outside this fixture.
- AC-4: A command rejected before dispatch to a stopped/unready widget returns 409 without queuing. Once dispatched, timeout/transport failure has an unknown outcome (504); it may still execute and must not be retried automatically.
- AC-5: A widget frame cannot read shell/sibling DOM or use its origin to invoke runtime lifecycle operations. Frame policy restricts embedding to the shell.
- AC-6: Runtime callers tolerate absent endpoints and cancellation. Readiness is based on actual widget response, not merely container existence.
- AC-7: Browser fixture cleanup removes only its own containers, image tags and exported PFX copy. The existing development certificate and its trust remain unchanged.

## Implementation choices for this proof

~~Generate and temporarily trust a certificate per fixture.~~ Superseded by the
owner's request to reuse one trusted development certificate, 2026-12-05.
Use `shell.dev.localhost`, `calendar.dev.localhost` and `org.dev.localhost` on one
loopback HTTPS port. Export an existing valid, trusted ASP.NET development
certificate covering `*.dev.localhost`; delete only the exported copy afterward.
Never modify certificate trust or ignore HTTPS errors.

A generated session token is passed in a URL fragment, removed from the URL, and
kept in shell session storage. The widget fixtures contain no real business data.
Their own-origin read/write interfaces are fixture APIs, not a production identity
design. Polling supplies availability for this proof; SSE remains unselected.

## Test sequence and limits

Work one failing behavior at a time, starting with runtime HTTP authorization,
then lifecycle/command semantics, then real HTTPS browser embedding and isolation.
Collect C# OpenCover/CRAP and TypeScript/build/browser results. This slice does
not prove remote-shell/local-network prompts, gRPC, durable events, SQLite,
approved-folder installation, startup at logon, or production certificate issuance.

## Verification and usage

Verified on 2026-12-05:

| Criterion | Evidence |
| --- | --- |
| AC-1 | `RuntimeHttpTests`: missing/wrong credential, missing/widget mutation origin, wrong host, unknown widget, and arbitrary operation are rejected. |
| AC-2 | `BrowserEndToEndTests` launches real Chrome and two Podman widgets; separate `*.localhost` HTTPS frames load with `ignoreHTTPSErrors: false`. |
| AC-3 | Fixed view/command availability gating passes. No declarative contribution manifest is implemented or proved. |
| AC-4 | Stopped-target rejection/non-queuing passes. `CommandTimeoutTests` reproduces a late write after timeout and checks 504/outcome-unknown reporting; this is not a non-execution guarantee. |
| AC-5 | Frame isolation/control check now independently rereads authenticated runtime availability after a poll interval; host/origin guards and `frame-ancestors` policy are also checked. |
| AC-6 — partial | Missing/paused targets and actual readiness are tested. Runtime request-abort tokens are not propagated; native wrapper cancellation does not prove this criterion. |
| AC-7 | Fixture asserts its containers/image no longer exist. `CertificateTests` verifies reuse, valid TLS names, exported-copy deletion, and unchanged source certificate/trust. |

- Current browser-runtime suite: 16 .NET cases pass, including the unknown-outcome regression, certificate reuse and two HTTPS wrappers running three real Chrome scenarios.
- Isolated shell browser checks: 5 pass. TypeScript/Vite build passes.
- Native Podman suite: 11 cases pass; ecosystem suite: 7 pass. See their specifications for scope.
- OpenCover/CRAP has no score above 30. Child-process server execution is not included in that coverage measurement.

Current [dated source-matched evidence](../../TestResults/2026-12-05/review-052025/README.md)
retains TRX and separate local/remote screenshots. Historical unarchived screenshots
could be overwritten by other suites; outputs now have separate directories.

Tests progressed from missing authorization/routing/lifecycle behavior to working
public HTTP seams. A delayed-widget-script browser regression reproduced a lost
click; the widget now enables its control only after binding and initial refresh.
Node's separate DNS/trust behavior was a test-harness issue: actual browser
checks now run through Chrome, without certificate-validation bypasses.

Remote permissions, gRPC, durable events, SQLite/outbox and approved releases
are verified in [remaining stack validation](remaining-stack-validation.md).
Production identity/certificate provisioning and agent startup remain open.

[Browser Runtime Spike Usage](../vault/Browser%20Runtime%20Spike%20Usage.md).
