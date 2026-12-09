# Prompt: align the implementation with adopted prior art before it grows

Status: prompt for a future session, written 2026-12-05. It follows
[first-shell-hardening.md](first-shell-hardening.md) and reshapes that prompt's
remaining steps. It authorizes **behaviour-preserving refactoring only**. Any
new behaviour named below must first go through feature delivery.

---

You are restructuring `M:/MyShell` (`src/`, `tests/`) so that its seams match the
prior-art patterns the owner has adopted. The workspace has one widget, one
runtime and one shell. Restructure now, while that is still cheap and before
more widgets and features are added. Follow `AGENTS.md` and
`.agents/skills/feature-delivery/SKILL.md`; they override anything below.

## 1. Read first

- `docs/vault/Project Goal.md`, `Ecosystem Map.md` and `Prior Art.md`, which
  links each adopted prior-art answer to its canonical note (rationale in
  `docs/reviews/prior-art-review.md`; don't redo the review):
  - FDC3 contexts, intents and app directory;
  - activation events and a stopped-but-startable state;
  - when-clause enablement;
  - versioned manifests with host-compatibility and dependency fields;
  - composition by consuming capabilities, not by containment;
  - a Teams-style widget SDK;
  - identity forwarded at the ingress proxy;
  - signed releases;
  - a placement field (VS Code `extensionKind`);
  - a reconciling runtime;
  - CloudEvents/AsyncAPI.

  These are agreed directions, not agreed features. If a note contradicts this
  prompt, stop and ask one focused question.
- `docs/vault/Backend Engineering Standards.md`, the governing engineering standard.
- `docs/vault/First Shell Hardening.md`, `docs/decisions/first-shell-hardening.md`,
  `docs/reviews/runtime-hardening-spec.md` and the `## Verification` section of
  `docs/features/first-shell-scenario.md`, which records what is already done.
- The acceptance features in `tests/Runtime/Runtime.Acceptance/*.feature`. They remain
  the behavioural specification; this refactor must not weaken them.
- Skills: `codebase-design`, `making-illegal-states-unrepresentable`,
  `aln-gauntlet` (full path for the runtime, light path for the calculator), `tdd`.

If the vault contradicts this prompt, the vault wins: ask one focused question.

## 2. Goal fit

The [Project Goal](../vault/Project%20Goal.md) needs many independent widgets
that cooperate, and contributors other than the owner. Each adopted pattern
needs a seam in the code: a manifest that can grow without breaking, a runtime
that reconciles state, a central place that decides enablement, and an SDK that
widgets depend on. If those seams don't exist before the second widget arrives,
every later feature has to be retrofitted across duplicated code. This work
creates the seams and nothing behind them.

## 3. Boundary: refactor versus feature

| Allowed here (no observable change) | Not allowed here (feature delivery first) |
| --- | --- |
| Moving, splitting and renaming modules; introducing interfaces and ports | Activation events or starting a widget on demand |
| Replacing imperative orchestration with a reconciler that behaves the same | Intents, context broadcast, or an app directory API |
| One source of truth for contract types (C# and TypeScript) | When-clause syntax in manifests |
| Extracting the bridge into a widget SDK package with the same protocol | New SDK capabilities (theme, notify, settings, identity) |
| A release-verification port whose only implementation is SHA-256 | Signature verification |
| A pure enablement function reproducing today's rules | New enablement conditions |
| Runtime hardening steps already agreed (§5) | CloudEvents, brokers, events of any kind |

**Do not add speculative, untested code.** Don't add empty manifest fields,
unused states or interfaces with no callers. A seam earns its place by being
exercised by today's behaviour. Contract wire-format changes are the exception
covered in §6: they need owner confirmation first.

## 4. Verified current hotspots

These are facts as of 2026-12-05. Re-verify each one before acting.

**Contracts**
1. `src/Platform/Shell/src/contracts.ts` is a hand-written mirror of `Widget.Contracts`.
   Its `Widget.state` is `string`, with nullable fields that depend on it.
2. `WidgetManifest.Hosting` (container port, health and manifest paths) is
   runtime-facing data, but it sits inside the widget-facing manifest that the
   shell receives. The hardening design says *the release* declares these.
3. `bridgeProtocolVersion` and the message shapes are defined separately in
   `src/Platform/Shell/src/presentationBridge.ts` and
   `src/Calculator/Calculator.Ui/wwwroot/presentation-commands.js`.

**Runtime**
4. `Registry` stores `Widget` records with string states and nullable fields
   that depend on the state. Logs and state share one lock and one revision counter.
5. `ReleaseMonitor` runs an imperative job and removal state machine (`_seen`,
   `_invalid`, `_jobs`, `_removals`) and also scans, validates, hashes, copies
   and logs.
6. `Containers` mixes the Podman CLI, readiness polling, endpoint tracking,
   capability relay (it returns `IResult`), health refresh and naming
   (prefix + id). It still defaults `Shell:Connection` to `myshell-spike`.
   It derives the origin from the widget id.
7. `ChangeStream` polls the registry every 250 ms for each SSE client.
8. `Program.Main` contains the auth, host and origin guards, CSP, widget proxy
   routing and endpoint mapping inline.

**Shell**
9. Enablement rules are scattered across `App.tsx`: a state filter list,
   `state !== 'ready'` checks and `commandsReady`. `App.tsx` also mixes registry
   projection, view hosting and command invocation.

## 5. Target shape

Aim for this structure. Decide the exact names through `codebase-design`.

**Contracts: one source, three audiences**
- Split the widget **manifest** (what the shell and other widgets see: identity,
  version, views with their commands, capabilities) from the **release
  descriptor** (what the runtime needs: image, digest, hosting). Hosting moves to
  the release descriptor. This is a wire change; see §6, question 1.
- Make one schema the source for both C# and TypeScript, either generated or
  checked by a contract test that fails on drift. The TypeScript registry types
  become discriminated unions that mirror the runtime's closed lifecycle.
- Contract versioning stays explicit. Later host-compatibility (`engines`) and
  dependency fields must be additive under that versioning.

**Runtime: a reconciler, after Home Assistant Supervisor and Kubernetes**
- `Runtime.Domain` (pure):
  - value objects;
  - a closed lifecycle union;
  - **desired state**: approved releases plus the catalog;
  - **observed state**: owned containers plus probe results;
  - a pure `Plan(desired, observed) → actions` function.

  Every RH05–RH08 reconciliation rule becomes a unit-testable property of `Plan`.
- `Runtime.Infrastructure` (adapters behind ports):
  - release source (folder watcher with a safety rescan);
  - release verifier (SHA-256 only, matching today's behaviour);
  - artifact staging;
  - container runtime (Podman);
  - readiness probe;
  - installation catalog (SQLite, already agreed);
  - endpoint allocator.
- An action executor applies the planned actions with bounded concurrency and
  records intent before effects. It replaces the `ReleaseMonitor` job maps.
- Registry: read model plus change feed. Use bounded subscriber channels, with
  slow subscribers coalescing to the latest snapshot, so SSE pushes on change.
  Interaction logs are a separate stream.
- **Ingress** (YARP routing, the auth/host/origin guards and CSP) is a named,
  tested middleware slice. This is where forwarded identity will later attach;
  don't implement identity now.
- Host: a thin `Program` with `Add*`/`Map*` extensions and validated options. The
  Podman connection is required configuration.
- Time-boxed spike, reference only: can `podman kube play` (or Quadlet-style
  declarative units) act as the container-runtime adapter's executor? Record the
  finding in the vault. Adopt it only if the owner agrees and the RH scenarios
  still pass.

**Widget SDK: after the TeamsJS SDK**
- Create a package (for example `src/Platform/WidgetSdk`, TypeScript and published as ES
  modules). It owns the bridge protocol version, the message types and the
  presentation-side `PresentationCommandReceiver`. The shell imports the same
  types for its side.
- The calculator consumes the SDK instead of its own copy. The protocol and
  behaviour stay identical; the existing bridge tests prove it.

**Shell: projection, enablement, hosting**
- A pure registry projection turns the snapshot into contributions, each with
  its enablement. One pure `enablement(contribution, state)` function
  reproduces today's rules exactly. It is the seam for when-clauses and
  activation later.
- `App.tsx` keeps only binding. View hosting and command invocation each get a
  hook or component.

## 6. Questions for the owner. Grill one at a time before any wire or lifecycle change

Give a recommendation and its tradeoff for each. Record each answer in the vault
and the feature spec.

1. **Manifest/release split.** Recommended: move `hosting` to the release
   descriptor and bump the contract version to 2. There are no third-party
   widgets yet, so a clean break is cheaper than staying compatible with v1.
2. **Lifecycle union.** Recommended: model today's states only, with
   deliberately stopped containers shown as `Unavailable` (as now). Add
   `Stopped`/startable together with the activation feature, not before.
   Confirm this ordering.
3. **Single contract source.** Recommended: a JSON Schema committed in
   `Widget.Contracts`, with generated TypeScript types and C# tests that check
   the records against it. The alternative is C# as the source with an exported
   schema. Either way, third-party widgets in any language need the schema.
4. **SDK packaging.** Recommended: a workspace-local TypeScript package bundled
   into each widget's assets, not a CDN or runtime-served script. That keeps
   widget releases self-contained and verifiable by hash.
5. **Reconciler executor.** Confirm the `kube play` spike is wanted. Otherwise
   go straight to a direct Podman adapter.

## 7. Sequence

Each step starts and ends green. Pin behaviour with characterization tests at
the public boundaries before moving code: calculator HTTP, runtime HTTP/SSE with
a real folder and Podman, shell unit and Playwright tests, and the real
Chrome/HTTPS/Podman flow.

0. **Safety net.** The workspace is not a git repository. Ask the owner to
   initialise one, or agree another snapshot method, before the first move.
   Record the baseline: run every suite and keep dated evidence in `TestResults/`.
1. **Widget SDK extraction** (shell + calculator). Smallest and isolated; this
   removes the duplicated protocol.
2. **Shell projection and enablement.** Pure functions with unit tests; the
   Playwright suite unchanged and green.
3. **Contract source of truth** (after question 3). Add the drift test first and
   watch it fail on a deliberate mismatch. Then the manifest/release split
   (after question 1), test-first, with release fixtures updated.
4. **Runtime domain.** Lifecycle union, value objects, `Plan`. Property tests for
   the reconciliation rules (`dotnet-skills:cscheck`).
5. **Runtime adapters and catalog.** Ports, SQLite catalog, allocator. Real-Podman
   tests stay at the adapter boundary; orchestration tests use fakes.
6. **Executor replaces `ReleaseMonitor`/`Containers`.** Bind the RH acceptance
   scenarios one at a time: a meaningful red, then green. Keep the fixed
   arbitrary-folder regression.
7. **Change feed, ingress slice, thin host.** Remove the per-client 250 ms loop
   and the `myshell-spike` default.
8. **Gates.** `aln-cleaner` (CRAP ≤ 30, DRY), `aln-architect` (dependency
   direction, with no reference from Runtime to the calculator or the spikes),
   `aln-hardener` on `Plan`, the lifecycle transitions and release validation,
   then `aln-qa` with fresh dated evidence.

Steps 4–8 are the remaining hardening steps from the hardening prompt,
reorganised around the reconciler. They don't duplicate them. The vault's
`First Shell Hardening` note already records this resequencing; update its
status as steps complete.

## 8. Documentation

- `docs/features/first-shell-scenario.md`: verification table with
  criterion → test, commands, results and dates. Record contract v2 if it is
  agreed.
- `docs/vault/Shell Usage.md`: any changed commands, release format or
  configuration (the required Podman connection).
- Vault notes with dated statuses: `First Shell Hardening`, `Shell Contributions`,
  `Widget Distribution`, `Widget Availability`, `Container Hosting`, and a short
  note for the widget SDK linked from `Ecosystem Map`. Strike through what is
  superseded; never delete it.
- Contributor-facing: the schema location and the SDK package's purpose, in a
  brief note linked from `Third-Party Widgets`.

## 9. Done means

- Every pre-existing passing test still passes, and every bound RH scenario
  passes in a fresh run on the final code.
- No duplicated contract or protocol definitions; the drift test exists.
- Runtime orchestration is a pure `Plan` plus an executor; no imperative job maps.
- No spike defaults, no per-client polling, no string lifecycle states in C# or
  TypeScript.
- The aln gates pass, with evidence retained.
- Vault, spec and behaviour agree. None of the deferred features from §3 have
  been started.

Report what changed, the actual results (including anything unrun or failing),
the answers to §6, and the remaining limits.
