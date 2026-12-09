---
status: developed
status_date: 2026-12-06
---
# Widget Contract

The versioned contract every widget release follows. It is the stable interface
other contributors build against, which the [[Project Goal]] needs.

- Source of truth (agreed and developed 2026-12-05): the hand-written JSON Schema at
  `src/Platform/Widget.Contracts/widget-contract.schema.json`. Contributors in any language
  read this file.
- Contract version 1 has two parts:
  - the **manifest**: id, title, version, views with their commands, and
    capabilities. The shell and other widgets see it. The widget serves it unchanged
    at its manifest path.
  - the **release descriptor** (`release.json`): the manifest, plus `hosting`
    (container port, health path, manifest path), the image name, and the SHA-256 of
    `image.tar`. Only the runtime uses the descriptor fields.
- ~~Hosting inside the manifest.~~ Moved to the release descriptor on 2026-12-05,
  still contract version 1: no real widgets needed compatibility.
- How the copies are kept in step:
  - C# records and validation live in `Widget.Contracts`.
    `tests/Platform/Widget.Contracts.Tests/SchemaDriftTests` fails if property names, JSON
    kinds, required fields, id/path/hash patterns, the port range or the HTTP
    methods differ from the schema.
  - TypeScript types are generated into the [[Widget SDK]] (`src/contract.ts`,
    `npm run contract:generate`). A unit test and the SDK build fail if they are
    stale.
- Developed 2026-12-06, still contract version 1: a command may carry
  `developerOnly` (optional, default false). It is the contract's first optional
  property; the drift test allows one only when the schema and the C# record give it
  the same default, so older documents keep their meaning. C# omits it when false.
  See [[Shell Contributions]].
- Rules the schema can't express are enforced by validation: unique view, command
  and capability ids.
- Numbers must be JSON numbers. Since 2026-12-05, a port written as a string makes
  the release invalid.
- ~~Not yet covered: the runtime's registry snapshot.~~ Covered 2026-12-05:
  - `RuntimeSnapshot`, `Interaction` and `WidgetStatus` describe what the shell
    receives. `WidgetStatus` is a union keyed by `state` (see [[Widget Availability]]),
    and each branch states which fields are guaranteed. For example, `ready` always
    has an origin and a manifest, and `failed` always has an error.
  - The JSON is unchanged. The shell uses the generated union types.
  - `tests/Runtime/Runtime.Domain.Tests` checks that every reachable lifecycle state
    conforms to its branch.

[[Third-Party Widgets]] · [[Widget Distribution]] · [[Shell Contributions]] · [[Ecosystem Map]]
