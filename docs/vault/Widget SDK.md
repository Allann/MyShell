---
status: developed
status_date: 2026-12-05
---
# Widget SDK

The widget-facing package that owns the shell→presentation bridge protocol, following
the TeamsJS SDK pattern from [[Prior Art]]. It advances the [[Project Goal]] by giving
every widget, including those from other contributors, one tested definition of how
the shell talks to it.

- Agreed 2026-12-05: a workspace-local TypeScript package, `src/Platform/WidgetSdk`
  (`@myshell/widget-sdk`). It compiles to plain ES modules with `tsc`, no bundler.
- Each widget bundles the compiled SDK into its own assets (the calculator copies it
  to `wwwroot/sdk/` when it builds), so it ships in the widget's image and the
  release hash covers it. Not served by the runtime or a CDN.
- Developed 2026-12-11: the build is incremental (`incremental` in `tsconfig.json`, build info in `dist/`), so building an unchanged SDK rewrites nothing. Widgets record the bundled files' timestamps in their static asset manifests, so rewriting them changed every widget's image (see the [Default scenario](../features/default-scenario.md)).
- Developed 2026-12-05: the SDK exports the [[Widget Contract]] types, generated from its schema (`npm run contract:generate`; the build fails if they are stale).
- Developed 2026-12-05, protocol and behaviour unchanged:
  - it owns the protocol version (1), the command and acknowledgement message shapes
    and guards, and `PresentationCommandReceiver`;
  - the shell's `PresentationBridge` imports the same definitions;
  - tests are in `tests/Platform/WidgetSdk.Unit`.
- Planned, not started: publishing as a versioned package for third-party widgets.
  Further capabilities (theme, notifications, settings, identity) each need a
  feature agreement first.

Usage: [[Shell Usage]] · [[Third-Party Widgets]] · [[Widget Presentations]] · [[Ecosystem Map]]
