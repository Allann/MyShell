---
status: in-progress
status_date: 2026-12-24
---
# Authentication Usage

Who the runtime says is using a widget.
This covers slice 1 of the [authentication specification](../features/authentication.md): one person on their own PC.
Signing in through Keycloak, for shared installations, is planned and not available yet.

## On your own PC

Open the launch URL the runtime prints, as before (see [[Shell Usage]]).
The shell exchanges its launch token for a session, and you are the local owner in the shell and every widget.

- Your login subject is `administrator`, so data People and Leave already hold for you stays yours, if the widget keeps its data. In the Default scenario a changed widget starts empty (see [[Default Scenario Usage]]).
- The shell shows "Signed in as administrator": in the header, or in the menu bar of the spatial layout.
- You always have HR rights in People, even when other people hold `HR`. Leave differs: you are its HR administrator only until someone holds `HR`.
- Opening a widget's address without going through the shell first shows nothing: the runtime answers 401.
- Restarting the runtime ends the session. The shell signs in again when it reconnects; reload a widget that still shows nothing.
- Shell and widgets share one session per browser. Close the browser to end it.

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
- `IsLocalOwner` is true only on a personal PC. Do not use the platform role for data rights.
- Only `Subject` identifies a person. Username and email are for display.
- Mark snapshots and facts with `.ForTheRuntimeOnly()`: they skip the widget's own visibility rules.
- Health and the manifest stay open, because the runtime reads them before the widget is ready.
- A widget that does none of this still installs, but anything on the PC can call its port directly.

## Limitations

- **Not for shared use yet.** There is no Keycloak sign-in, sign-out or session limit (slice 2).
- Organisation and Calendar know who is asking but let everyone make changes (slice 3).
- Browsers ignore ports in cookies, so another local site under `dev.localhost` would receive the session cookie. Don't run untrusted ones there.

[[Usage Index]] · [[Security and Isolation]] · [[Shell Usage]] · [[Widget SDK]]
