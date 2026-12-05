---
status: discussed
status_date: 2026-12-05
---
# Technology Options

Initial assessment; no selection or performance measurements. Backend preference: C#.

Current direction: separate processes, widget-served embedded web UIs, Windows,
and local Linux containers. gRPC is a candidate. Earlier alternatives below are
comparison material; see [[Widget Execution]] and [[Shell Contributions]].

| Backend | Advantages | Tradeoffs |
| --- | --- | --- |
| C# / .NET | Existing expertise; headless integration testing; local/server publishing. | Process overhead; deployment modes and shared contracts need care. |
| TypeScript / Node.js | Shared language with web UI; useful for orchestration and integrations. | Runtime input validation; CPU work needs deliberate isolation; ecosystem maintenance. |
| Go | Compiled executables; concurrency-oriented design. | New language; less reuse of existing C# domain experience. |
| Rust | Memory safety without garbage collection; control over native resources. | Ownership learning and development cost; no demonstrated need to replace C#. |

| Presentation stack | Advantages | Tradeoffs |
| --- | --- | --- |
| Web UI + Electron | Bundled Chromium; consistent web engine; desktop process access. | Bundled runtime footprint; JS/TS host; maintain desktop/browser versions. |
| Web UI + Tauri | System webview; external backend executables supported. | Rust host tooling; webview differences; platform-specific packaging. |
| C# host + embedded web UI | Keeps host code in C#; widget UI remains web-based. | Browser embedding and isolation need evaluation; native Avalonia widget views are outside the chosen UI direction. |
| ~~C# UI + Avalonia~~ | ~~C#/XAML; desktop platforms and WebAssembly targets.~~ | ~~Shared UI runtime conventions; dynamic widget composition still needs proving.~~ Superseded by widget-served web UIs; see [[Widget Presentations]]. |
| Browser UI + local host | Web delivery; desktop wrapper can be deferred. | Browser alone cannot silently manage arbitrary local folders and processes. |

- Recommendation: keep C# backends on the shortlist's first position.
- ~~Compare Electron and Tauri for the shell first.~~ Superseded as the leading preference: explore [[Browser Shell]] first; desktop hosts remain alternatives.
- Agreed: separate widget processes; the connection overhead tradeoff is accepted.
- Compiled versus interpreted does not determine safe live replacement; see [[Compilation and Updates]].
- Framework choice does not supply capability discovery, dependency handling, or folder installation.
- Agreed 2026-12-05: build the web shell first and run it in a browser; then wrap the same shell in Electron as the next slice, VS Code-style. Shell code must not depend on the wrapper.
- Open: Electron security configuration and packaging; connection protocol; container policy.

Sources: [.NET deployment](https://learn.microsoft.com/en-us/dotnet/core/deploying/),
[backend tests](https://learn.microsoft.com/en-us/aspnet/core/test/integration-tests?view=aspnetcore-10.0),
[Node processes](https://nodejs.org/api/child_process.html),
[Go](https://go.dev/doc/faq),
[Rust ownership](https://doc.rust-lang.org/book/ch04-00-understanding-ownership.html),
[Electron](https://www.electronjs.org/docs/latest/tutorial/process-model),
[Tauri webviews](https://v2.tauri.app/concept/process-model/),
[Tauri sidecars](https://v2.tauri.app/develop/sidecar/),
[Avalonia platforms](https://docs.avaloniaui.net/docs/supported-platforms),
[.NET unloading](https://learn.microsoft.com/en-us/dotnet/standard/assembly/unloadability).

[[Ecosystem Map]] · [[Technology Direction]] · [[Widget Presentations]] · [[Local and Shared Hosting]]
