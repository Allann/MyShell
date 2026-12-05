---
status: discussed
status_date: 2026-12-05
---
# Compilation and Updates

- Priority raised: easy code changes and updates without disrupting widget use.
- TypeScript normally becomes JavaScript; some runtimes strip types at load time.
- Executing a script afresh can pick up changed files; running modules retain loaded code and state.
- JavaScript module caching means editing a file does not automatically update a running widget.
- Both JavaScript and C# runtimes can compile code during execution; speed needs workload measurements.
- Agreed: separate widget processes allow replacement without unloading code from the shell.
- Updates still need to handle active work, connections, subscriptions, and state.
- Backend language and activation/recovery mechanisms remain open.

Sources: [TypeScript](https://www.typescriptlang.org/docs/handbook/typescript-from-scratch),
[Node type stripping](https://nodejs.org/api/typescript.html),
[module caching](https://nodejs.org/api/modules.html#caching),
[V8 compilation](https://v8.dev/blog/sparkplug),
[.NET execution](https://learn.microsoft.com/en-us/dotnet/standard/managed-execution-process),
[.NET unloading](https://learn.microsoft.com/en-us/dotnet/standard/assembly/unloadability).

[[Technology Options]] · [[Widget Distribution]] · [[Widgets]]
