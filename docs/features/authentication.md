# Authentication

Status: Agreed, 2026-12-24; slice 1 developed 2026-12-24, its automated checks pass; slice 2 developed 2026-12-24, its automated checks pass and the manual pass with a real passkey is pending; slice 3 developed 2026-12-24, its automated checks pass.
~~Draft proposal, 2026-12-24; not agreed.~~
The owner confirmed the whole draft, including the items proposed while writing it up, on 2026-12-24 ("yes, agreed, mark it confirmed but skip the spike. we have done KeyCloak before").

## Problem and outcome

People and Leave decide what someone may see from the `X-MyShell-Subject` header, but nothing proves who sent it.
That is tolerable on one PC and unsafe on a shared server holding real HR data.

After this feature, every request that reaches a widget through the shell carries an identity the runtime has verified.
This advances the [Project Goal](../vault/Project%20Goal.md): the same widgets can serve one person on a local PC or many people on a shared on-premises server.

## What is wrong today

Found by reading the code on 2026-12-24:

1. Widget origins are proxied before any credential check (`ShellIngress`).
2. A client's own `X-MyShell-Subject` header is passed on to the widget (`WidgetRouting`).
3. Shell commands reach widgets with no identity (`Containers.InvokeCapability`).
4. People and Leave treat a request without the header as the installing administrator.
5. Widget containers publish loopback ports and share a Podman network, so a process on the server, or another container, can call a widget directly and claim any identity.
6. Organisation and Calendar do not read the viewer at all, so anyone who reaches them can change anything.
   Organisation holds the `HR` designation, so a user could give themselves HR rights in People and Leave.
7. The runtime listens only on loopback, with the development certificate, so it cannot yet serve a shared installation.

## Scope

### Modes

- **Local** (the default): one person on their own PC, without Keycloak.
  The launch token starts a session, and its holder is the local owner, who is also the platform administrator.
  The runtime listens on loopback only.
  The local owner's subject is `administrator`, the value People and Leave already use, so existing local data keeps working.
  Scripts and tests may still send the launch token as a bearer credential to the runtime API.
- **Shared**: people sign in through Keycloak.
  The runtime refuses to start, naming what is missing, unless Keycloak, the installing administrator, a listening address and a certificate are configured.
  The launch token is not accepted.

### Sign-in and sessions

- The runtime is the OpenID Connect client, using the authorization code flow with PKCE.
  Widgets and browser code never receive Keycloak tokens or the session credential.
- Keycloak is configured for passkeys, with no user passwords and no public sign-up.
- An administrator adds a person in Keycloak, which emails a short-lived link to register a passkey.
  For a lost passkey, the administrator removes it and sends a new link.
- A session ends after 30 minutes without activity, or 10 hours after sign-in.
  Background updates do not count as activity.
- The runtime checks with Keycloak about every 5 minutes.
  A disabled account ends the session; a changed role takes effect.
  If Keycloak cannot be reached at the check, the session ends.
- Signing out ends the session for the shell, every widget and Keycloak.
- These times are installation settings.
- Sessions are held in memory, so restarting the runtime signs everyone out.

### Identity given to widgets

- The runtime removes any identity headers sent by a client, then sets its own on every proxied request and shell command.
- `X-MyShell-Subject` carries Keycloak's permanent account id, or `administrator` for the local owner.
- Further headers carry the username, email and platform role, for display and for the unlinked-login list.
- The runtime adds a secret unique to each widget installation, and a widget refuses identity headers without it.
  This closes gap 5.
- In the platform, a request with no verified identity is refused; it is never treated as the administrator.
  A widget run on its own for development keeps today's behaviour, only when explicitly configured to.
- Requests made by the runtime itself, such as health checks and event snapshots, are marked as the runtime's.
  Snapshots, and the lists of published facts (`/api/facts`), are refused to signed-in users, because they bypass each widget's visibility rules.
- State-changing requests to a widget must come from that widget's own origin, so one widget's page cannot act on another.

### Platform roles

- **User**: may open every installed widget.
  Each widget enforces its own data rules.
- **Platform administrator**: also sees the developer tools and runtime log.
  This is enforced by the runtime, not only hidden in the shell.
- Roles are assigned in Keycloak and grant no HR rights.
- ~~The installing administrator keeps HR rights only until someone holds the `HR` designation, as now.~~
  The installing administrator keeps HR rights until someone who holds the `HR` designation also has a linked login, and gets them back if the last such link or designation ends (decided 2026-12-24).
  Otherwise the first HR designation would leave nobody able to link the first HR login.
  People, Leave and Organisation all use this rule.
  In People and Leave, the local owner of a personal PC always keeps them, because nobody else can sign in there (decided 2026-12-24).
  The runtime says so with its own header, `X-MyShell-Local-Owner`, never through the platform role.
- The shell shows who is signed in, in both layouts (decided 2026-12-24).

### Linking logins to people

- People records a login it has not seen before, with its username and email.
- HR sees unlinked logins and confirms which person each belongs to.
  An email match may be suggested but is never applied automatically.
- People publishes confirmed and removed links, and Leave follows them.

### Changing Organisation and Calendar

- Everyone signed in may read both.
- HR may change Organisation, and so may the installing administrator until someone who holds `HR` can sign in (see Platform roles).
- Platform administrators may change Calendar.
- Managers cannot change their own teams in Organisation; they ask HR.
- Without the Organisation rule, anyone could grant themselves HR rights.

### Excluded

- Access to individual widgets by person or group.
- Installing, running or backing up Keycloak for a shared installation.
- Managing Keycloak accounts from inside MyShell.
- Other identity providers, including Windows sign-in.
- Offline use of a shared installation.

## Delivery slices

Each slice is its own pull request, or several small ones.

0. ~~**Spike**: prove Keycloak passkey registration, the emailed invitation, recovery and sign-out in Chrome, and one session working across the shell and embedded widget origins.~~
   Skipped 2026-12-24 by the owner, who has used Keycloak before.
   Slice 1 proves the shared session across widget origins; slice 2 proves the Keycloak flows.
1. **Verified identity, local mode**: sessions, header handling, the per-installation secret, and the change to widgets.
   This closes gaps 1 to 5 without needing Keycloak.
2. **Shared mode**: Keycloak sign-in, session limits, roles, network address and certificate.
3. **Rules and links**: Organisation and Calendar permissions, and login links from People to Leave.

Shared mode must not hold real HR data until all of them are complete.

## Acceptance criteria

Slice 1:
- AC-1: Without a session, requests to the runtime API and to every widget origin are refused, and nothing reaches the widget.
- AC-2: Opening the launch URL signs in the local owner; the shell and embedded widgets work, and existing People and Leave data still belongs to `administrator`.
- AC-3: A client that sends its own identity headers has them replaced; the widget sees only the runtime's values.
- AC-4: A command run from the shell reaches the widget with the signed-in person's identity.
- AC-5: A direct request to a widget's published port with an identity header but not the installation secret is refused.
- AC-6: In the platform, People and Leave refuse a request with no verified identity.
- AC-7: A signed-in user cannot read a widget's event snapshot; the runtime still can, and event delivery keeps working.
- AC-8: A state-changing request to one widget from another widget's page is refused.

Slice 2:
- AC-9: Shared mode with any required setting missing refuses to start and names it. Local mode refuses a non-loopback address.
- AC-10: Someone not signed in is sent to Keycloak, signs in with a passkey and returns to the shell. The launch token is refused.
- AC-11: An invited person registers a passkey from the emailed link; an expired or used link is refused; after a lost passkey is removed, it no longer works and a new link does.
- AC-12: A session ends after 30 minutes without activity even while background updates continue, and after 10 hours regardless.
- AC-13: Disabling an account, or removing its administrator role, takes effect within 5 minutes. With Keycloak unreachable, the session ends at the next check.
- AC-14: After signing out, the shell and every widget refuse the old session, and signing in again needs the passkey.
- AC-15: A user cannot read the runtime log or developer-tools data, including by calling the API directly; a platform administrator can.
- AC-16: No Keycloak token or session credential is exposed to widget backends, page scripts or logs.

Slice 3:
- AC-17: A first sign-in appears to HR as an unlinked login; the person sees "Your login isn't linked to a person" until HR confirms it.
- AC-18: A matching email is suggested but not linked without HR's confirmation.
- AC-19: Renaming a Keycloak account keeps its link; a new account reusing an old username gets no link.
- AC-20: Confirming or removing a link in People reaches Leave through events.
- AC-21: Organisation and Calendar enforce the rules under Changing Organisation and Calendar; a user cannot grant themselves `HR`.

## Test boundaries

Tests are written first and seen failing, at these public interfaces:

- **Runtime over HTTP** (`Runtime.Tests`): AC-1 to AC-5, AC-7 to AC-9, AC-15 and AC-16, with a recording widget that shows exactly which headers arrive.
- **Sessions with a controlled clock and a fake identity provider** (`Runtime.Tests`): AC-12 and AC-13.
- **Widgets over HTTP** (`People.Tests`, `Leave.Tests`, `Organisation.Tests`, `Calendars.Tests`): AC-6, AC-17 to AC-19 and AC-21.
- **Events end to end** (`EventDelivery.EndToEnd`): AC-7 and AC-20.
- **Browser with real Keycloak and a test mail server in Podman**, using Chrome's virtual authenticator for passkeys: AC-2, AC-10, AC-11 and AC-14.
- **Manual**: one pass with a real device passkey, recorded under Verification.

## Decisions

All 2026-12-24:
- Keycloak, through OpenID Connect at the ingress ("use keycloak").
- Passwordless with passkeys; no password storage.
- Only shared installations need Keycloak.
- Enrolment and recovery by emailed invitation (option 1). Each shared installation needs an email server.
- HR confirms each login's link to a person (option 1).
- Two platform levels: user and platform administrator.
- A working-day session (option 1).
- Everyone reads Organisation and Calendar; HR changes Organisation, platform administrators change Calendar.
- The spike is skipped.
- In People, the local owner always keeps HR rights, and the shell shows who is signed in ("yes, keep HR rights and add the menu bar name").
- The same in Leave: the local owner is always an HR administrator ("yes, do the same for Leave").
- The installing administrator hands over HR rights "when HR can sign in": when someone holding `HR` has a linked login. ~~When someone holds `HR`.~~

## Verification

Slice 1, 2026-12-24, Windows 11, real Podman and Chrome.

| Criterion | Evidence |
| --- | --- |
| AC-1 | `IdentityTests` and `RuntimeHttpTests` (`Runtime.Tests`); `platform.spec.ts` in Chrome |
| AC-2 | `session.spec.ts`; `platform.spec.ts` (real runtime, containers and Chrome, runtime restart included); `IdentityTests` for the `administrator` subject. In the Default scenario on 2026-12-24 the widgets accepted the local owner, but existing data did not carry over: see below |
| AC-3, AC-4, AC-8 | `IdentityTests` (`Runtime.Tests`) |
| AC-5, AC-6 | `WidgetIdentityContract`, run by Calculator, Calendar, Organisation, People and Leave |
| AC-7 | `WidgetIdentityContract`, `IdentityTests`, and all 5 `EventDelivery.EndToEnd` tests |

- **Default scenario, 2026-12-24:** this slice changes every widget with data, so the next F5 reinstalled them empty, as [Default Scenario Usage](../vault/Default%20Scenario%20Usage.md) describes. "Existing data still belongs to `administrator`" (AC-2) therefore holds only where a widget keeps its data.
- **Open, found the same day:** the reinstalled People had no people, but Organisation's retained events said three people hold `HR`. That ends bootstrap mode, so the administrator had no HR rights and nobody could sign in as HR. ~~Needs a decision.~~ Decided and developed the same day: the local owner keeps HR rights. `People.Tests` `IdentityTests` and the end-to-end test that installs People after Organisation cover it.
- ~~**Open:** the shell shows nothing about who is signed in; only People and Leave do. Needs a decision.~~ Developed 2026-12-24: `session.spec.ts` (both layouts).
- ~~**Open:** Leave has the same rule. Once anyone holds `HR`, the local owner is no longer its HR administrator. Needs a decision.~~ Developed 2026-12-24: `Leave.Tests` `IdentityTests`.
- After the local owner change, 2026-12-24: `Runtime.Tests` 88 of 88, `EventDelivery.EndToEnd` 5 of 5, and the name seen in Chrome against a real runtime with no widgets installed. `Calendars.Acceptance` was not rerun.
- `Runtime.Tests` 86 of 86; `EventDelivery.EndToEnd` 5 of 5; `Runtime.Acceptance` 69 passed, 15 skipped.
- Domain, infrastructure, architecture, contract, event, HTTP and JavaScript unit suites pass.
- `spatial.spec.ts` 36 of 36. Not run: `integrated.spec.ts`.
- `platform.spec.ts` leaves its broker container running; remove `myshell-calendar-<id>-broker` by hand until its cleanup is fixed.
- No C# method changed here scores above CRAP 30.
- `Calendars.Acceptance` 139 of 139, real-shell Chrome test included. An earlier run failed 2, starting with a timeout in "Presentation commands accept only the shell parent"; the cause was not found, so it may be intermittent.
- Two `tools.spec.ts` shell tests fail with and without this change.
- The shell also refuses its API to requests announcing a widget's origin, reads included, because widget pages now share the session cookie.
- Fixed on the way: the unhealthy fault fixture could be built healthy, because Podman's build cache ignores the build argument; and `platform.spec.ts` expected 9 commands where Calendar declares 10.

Slice 2, 2026-12-24, Windows 11, real Podman, Chrome and Keycloak 26.8.4.

| Criterion | Evidence |
| --- | --- |
| AC-9 | `SharedOptionsTests` |
| AC-10, AC-11, AC-14 | `keycloak.spec.ts` (real Keycloak, mail server, HTTPS runtime and Calculator container, with Chrome's virtual passkey device); `SharedModeTests` |
| AC-12 | `SharedModeTests`, with a controlled clock |
| AC-13 | `SharedModeTests`; `keycloak.spec.ts` for a role change and a disabled account on an open page |
| AC-15 | `SharedModeTests`; `session.spec.ts` and `keycloak.spec.ts` for the shell |
| AC-16 | `SharedModeTests`; `keycloak.spec.ts` for page scripts and the runtime's log |

- Found by the real-browser test and fixed: Chrome showed its stored copy of a widget page after sign-out, without asking the runtime; and the runtime's request log held Keycloak's one-time sign-in code.
- `Runtime.Tests` 143 of 143; `EventDelivery.EndToEnd` 5 of 5; `Runtime.Acceptance` 69 passed, 15 skipped; `keycloak.spec.ts` 4 of 4; the other widget, domain and architecture suites pass.
- **Open:** `Calendars.Acceptance` 137 of 139, twice. Both failures are one browser test ("bundled bridge"), the one that timed out once during slice 1. It runs Calendar without the runtime, and slice 2 changes no Calendar file. The likely cause, from reading the code: Calendar rebuilds its whole page on each change, so a click made while a search refresh arrives is lost. Not fixed here.
- No C# method changed here scores above CRAP 30.
- The two `tools.spec.ts` failures recorded under slice 1 remain.
- Pending: the manual pass with a real passkey, and a look at the setup steps in Keycloak's console.

Slice 3, 2026-12-24, Windows 11, real Podman and Chrome.

| Criterion | Evidence |
| --- | --- |
| AC-17, AC-18, AC-19 | `LoginTests` in `People.Domain.Tests` and `People.Tests`; People and Leave UI tests |
| AC-20 | `LoginLinkTests` (`EventDelivery.EndToEnd`: real runtime, broker, People, Leave and Organisation containers); `LoginTests` in Leave's suites |
| AC-21 | `PermissionTests` in `Organisation.Tests` and `Calendars.Tests`, which try every endpoint that is not a read, so a new one can't be forgotten |

- Other results: People 91 domain, 40 HTTP and 42 UI tests; Leave 107 domain, 6 store, 31 HTTP and 27 UI; Organisation 117 domain, 9 store, 35 HTTP and 31 UI; Calendar 113 domain, 69 HTTP and 31 UI, and acceptance 139/139; Runtime 143/143, and acceptance 69 passed with 15 skipped; end to end 6/6; architecture tests pass.
- Eleven deliberate breaks of the new rules were each caught by a test.
- No C# method changed here scores above CRAP 30.
- The new screens were also checked in Chrome against People and Organisation running with the runtime's identity headers.
- Found by that check and fixed in People: every keystroke redrew the page and put the cursor back at the start, so "lee" was typed as "eel".
  ~~Leave and Organisation have the same defect, confirmed in Chrome the same day ("Payroll" becomes "lloryaP").~~ Fixed in Leave and Organisation the same day: typing no longer redraws a form, only Leave's balance preview.
- Added while building: People's own page says who made a request by name, because on a shared installation the login is only an id.
- Loading test data (`POST /api/sample`) now needs the same right as any other change.
- The two `tools.spec.ts` failures recorded under slice 1 remain.

Limitations:
- People records a login when its owner opens People, not at sign-in, so someone who only opens Leave isn't listed yet. Leave tells them to open People once.
- A linked login says nothing about whether its Keycloak account still works. If the only linked HR person's account is disabled, nobody can use HR rights until that account is enabled again; keep at least two people in HR.
- Leave takes only login links from other widgets until its slice 2, so who holds `HR` in Leave still comes from its test data.
- An Organisation that already followed People before this slice learns only links made afterwards. No shared installation existed then.

To run the real-Keycloak test, start Podman, build the runtime, then in `src/Platform/Shell`: `$env:SHELL_KEYCLOAK = "1"; npx playwright test keycloak.spec.ts`.
It creates and removes its own containers, and takes about 3 minutes.

## Usage guide

[Authentication Usage](../vault/Authentication%20Usage.md).
