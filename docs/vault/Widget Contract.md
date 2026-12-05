---
status: developed
status_date: 2026-12-05
---
# Widget Contract

The versioned contract every widget release follows. It is the stable interface
other contributors build against, which the [[Project Goal]] needs.

- Source of truth (agreed and developed 2026-12-05): the hand-written JSON Schema at
  `src/Widget.Contracts/widget-contract.schema.json`. Contributors in any language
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
    `tests/Widget.Contracts.Tests/SchemaDriftTests` fails if property names, JSON
    kinds, required fields, id/path/hash patterns, the port range or the HTTP
    methods differ from the schema.
  - TypeScript types are generated into the [[Widget SDK]] (`src/contract.ts`,
    `npm run contract:generate`). A unit test and the SDK build fail if they are
    stale.
- Rules the schema can't express are enforced by validation: unique view, command
  and capability ids.
- Numbers must be JSON numbers. Since 2026-12-05, a port written as a string makes
  the release invalid.
- Not yet covered: the runtime's registry snapshot. It joins the schema when the
  runtime's lifecycle is modelled (alignment step 4).

[[Third-Party Widgets]] · [[Widget Distribution]] · [[Shell Contributions]] · [[Ecosystem Map]]
