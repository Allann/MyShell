---
status: in-progress
status_date: 2026-12-24
---
# Authentication Usage

Who the runtime says is using a widget.
This covers the [authentication specification](../features/authentication.md): one person on their own PC, signing in to a shared installation through Keycloak, and who may see and change what there.
~~Don't put real HR data on a shared installation until slice 3 is complete.~~
All three slices are developed (2026-12-24).
Before holding real HR data, do the manual checks under Limitations.

## On your own PC

Open the launch URL the runtime prints, as before (see [[Shell Usage]]).
The shell exchanges its launch token for a session, and you are the local owner in the shell and every widget.

- Your login subject is `administrator`, so data People and Leave already hold for you stays yours, if the widget keeps its data.
  In the Default scenario a changed widget starts empty (see [[Default Scenario Usage]]).
- The shell shows "Signed in as administrator": in the header, or in the menu bar of the spatial layout.
- You always have HR rights in People and are an HR administrator in Leave, even when other people hold `HR`.
- Opening a widget's address without going through the shell first shows nothing: the runtime answers 401.
- Restarting the runtime ends the session.
  The shell signs in again when it reconnects; reload a widget that still shows nothing.
- Shell and widgets share one session per browser.
  Close the browser to end it.

## On a shared installation

- Opening the shell takes you to Keycloak, where you sign in with your passkey.
  There is no password.
- Your first passkey comes from an invitation: open the link in the email, choose **Register**, and name the passkey.
  The link works once and expires.
- **Sign out** is beside your name.
  It ends the session for the shell, every widget and Keycloak.
- After 30 minutes without activity, or 10 hours, the shell says "Your session has ended" and removes every widget.
  Choose **Sign in** to continue; anything unsaved in a widget is lost.
- Activity means a request from a widget or a command from the shell.
  Background updates of the shell don't count, and neither does typing that sends nothing.
- A widget that refreshes itself on a timer does count as activity, because the runtime can't tell the difference.
- Only platform administrators see the developer tools.

### Setting up Keycloak

[myshell-realm.json](../../deploy/keycloak/myshell-realm.json) is a ready realm for Keycloak 26: passkeys only, no sign-up, no passwords, the `myshell` client and the `platform-administrator` role.
It holds no secrets.
Give Keycloak these environment variables and start it once with `--import-realm`:

| Variable | Meaning |
| --- | --- |
| `MYSHELL_ORIGIN` | The shell's address, such as `https://shell.myshell.example.com` |
| `MYSHELL_CLIENT_SECRET` | A long random value, also given to the runtime |
| `MYSHELL_SMTP_HOST`, `_PORT`, `_FROM`, `_STARTTLS`, `_AUTH`, `_USER`, `_PASSWORD` | The email server for invitations |

Keycloak needs its own https address, and running and backing it up is outside MyShell.
Keep its session limits at least as long as MyShell's; the realm allows 1 hour idle and 11 hours in all.

### Setting up the runtime

Every setting is under `Shell`.
As environment variables, write `Shell__Keycloak__ClientSecret` and so on; never commit the secrets.

| Setting | Meaning |
| --- | --- |
| `Mode` | `Shared` (the default is `Local`) |
| `Origin`, `Port` | The shell's https address and port |
| `ListenAddress` | The address to listen on, such as `0.0.0.0` |
| `Certificate`, `CertificateKey`, `CertificatePassword` | A PFX, or a PEM and its key, covering the shell's host and `*.` its parent domain |
| `Keycloak:Authority`, `:ClientId`, `:ClientSecret` | The realm's address, such as `https://login.example.com/realms/myshell`, and the client |
| `Administrator` | The installing administrator's permanent Keycloak account id, shown as **ID** on the user's page |
| `Sessions:IdleLimit`, `:LongestLimit`, `:CheckInterval` | Optional: `00:30:00`, `10:00:00` and `00:05:00` unless set |

- The runtime refuses to start and names anything missing.
- Give MyShell a domain of its own, such as `shell.myshell.example.com`.
  The session cookie covers the shell's parent domain, so any other site there would receive it.
- Create the installing administrator's account in Keycloak first, because the runtime needs its id.
- Restarting the runtime signs everyone out.

### Looking after people

In Keycloak's administration console, in the `myshell` realm:

- **Invite**: add the user with an email address, then on **Credentials** choose **Credential reset** with **Register a passkey**.
  The invitation is valid for 12 hours unless you change it.
- **Lost passkey**: delete it on **Credentials**, then invite again.
  Encourage a second passkey.
- **Platform administrator**: assign the `platform-administrator` role.
  It gives no HR rights.
- **Leaver**: disable the account.
  Open sessions end within 5 minutes.
- If Keycloak can't be reached, sessions end at their next check.

### Linking logins to people

Keycloak knows accounts; People knows people.
HR says which account is whose.

1. The person signs in and opens People once.
   They see "Your login isn't linked to a person yet".
2. In People's **Requests** view, HR sees them under **Logins to link**, with their username and email.
3. If someone has the same work email, HR can choose **Link to** that person.
   Otherwise **Choose a person** searches by name or employee number.

- Check who it is before linking: from then on, that login acts as that person.
  A matching email is a hint, not proof.
- Renaming an account keeps its link.
  A new account with an old username is a different login.
- To remove or replace a link, open the person's profile and choose **Link login**.
- Leave and Organisation follow within moments.

### The first HR person

Until someone who holds `HR` has a linked login, the installing administrator has HR rights in People, Leave and Organisation.
So, as that administrator:

1. In People, create the person.
2. In Organisation, create a unit with the designation `HR` and place them in a position in it.
3. When they have signed in and opened People, link their login.

From then on they have HR rights and you don't.
Your rights return if no such person is left.
Keep at least two people in HR: MyShell can't tell when a linked account is disabled in Keycloak.

### Who may change what

| Widget | Read | Change |
| --- | --- | --- |
| Organisation | Everyone signed in | HR |
| Calendar | Everyone signed in | Platform administrators |
| People, Leave | By their own rules: see [[People Usage]] and [[Leave Usage]] | By their own rules |

- Without the right, the buttons are hidden, and a shell command says who to ask.
- Managers ask HR to change their team in Organisation.
- Test data can be loaded only by someone who may change the widget.
  The sample's HR people have linked logins, so **loading People's and Organisation's test data ends the installing administrator's HR rights**.
  Don't load it on an installation you intend to use.

## Running a widget on its own

A widget now refuses every request that did not come through the runtime.
To run one for development, say so:

```powershell
$env:MYSHELL_STANDALONE = "true"
```

It then believes whoever a request claims to be from, so never set this for real data.
When the runtime starts a widget it gives it a secret, and the widget then ignores this setting.

## For widget authors

- Reference `src/Platform/Widget.Identity` and call `app.UseWidgetIdentity(hosting)` before anything that serves a response.
- `HttpContext.GetCaller()` returns the signed-in user, the runtime itself, or a standalone caller.
- `IsLocalOwner` is true only on a personal PC.
  Do not use the platform role for data rights.
- For a widget everyone may read, put its API in a group with `.ChangesNeed(mayChange, refusal)`: every request that isn't a read is then refused unless `mayChange` says yes.
  Mark a calculation that only looks like a change with `.ChangesNothing()`.
- To know which person a login is, follow People's `login.linked` and `login.unlinked` (see [[Events Usage]]).
- Only `Subject` identifies a person.
  Username and email are for display.
- Mark snapshots and facts with `.ForTheRuntimeOnly()`: they skip the widget's own visibility rules.
- Unless a response has its own `Cache-Control`, the runtime adds `private, no-cache`, so a browser can't show a stored page after sign-out.
  Don't let browsers store personal data.
- Health and the manifest stay open, because the runtime reads them before the widget is ready.
- A widget that does none of this still installs, but anything on the PC can call its port directly.

## Limitations

- ~~**Not for shared use yet.** There is no Keycloak sign-in, sign-out or session limit (slice 2).~~
  Developed 2026-12-24.
  ~~Real HR data still waits for slice 3.~~
- Not yet done by hand: signing in with a real passkey.
- Setting up through the console as described here has not been walked through by hand; the tests use the same realm through Keycloak's administration API.
- The runtime sends only its own certificate, not the certificates between it and its authority.
  Browsers must already know those, or be able to fetch them.
- ~~A widget's test-data button (`POST /api/sample`) is not restricted by role yet (slice 3).~~
  Restricted 2026-12-24.
- ~~Organisation and Calendar know who is asking but let everyone make changes (slice 3).~~
  Restricted 2026-12-24.
- ~~Leave learns who holds `HR` only from its test data until Leave slice 2, so on a shared installation without that data the installing administrator stays its HR administrator.~~
  Since 2026-12-25 Leave follows Organisation's `HR` designations.
- Browsers ignore ports in cookies, so another local site under `dev.localhost` would receive the session cookie.
  Don't run untrusted ones there.

[[Usage Index]] · [[Security and Isolation]] · [[Shell Usage]] · [[Widget SDK]]
