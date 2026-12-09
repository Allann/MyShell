# Runtime hardening acceptance handoff

Status: review artifact — 2026-12-05. Specifier stage only; no production changes
or acceptance bindings. This supports starting, using and stopping independent
widgets in the [Project Goal](../vault/Project%20Goal.md). Governing agreement:
[first shell scenario](../features/first-shell-scenario.md),
[hardening design](../decisions/first-shell-hardening.md) and
[backend standards](../vault/Backend%20Engineering%20Standards.md).

The owner directed ordinary engineering judgment rather than further routine
questions. The choices below implement that direction; they are not new owner
quotes. Parent review precedes dispatch to coder. This artifact is not a permanent
architecture decision or a claim of delivered behavior.

## Reviewable artifacts

- [Installation.feature](../../tests/Runtime/Runtime.Acceptance/Installation.feature):
  publication, validation, readiness, duplicates, arbitrary-folder regression,
  removal, partial deletion and independent health recovery.
- [Reconciliation.feature](../../tests/Runtime/Runtime.Acceptance/Reconciliation.feature):
  durable runtime/installation identity, reuse, stopped containers, cache repair,
  offline withdrawal, ownership-safe cleanup and 24-widget allocation.
- [NotificationsAndFailures.feature](../../tests/Runtime/Runtime.Acceptance/NotificationsAndFailures.feature):
  missed events, disconnect/fallback, bounded work, cancellation, unknown outcome,
  failure cleanup, authorization and trusted TLS.
- [ShellPreservation.feature](../../tests/Runtime/Runtime.Acceptance/ShellPreservation.feature):
  narrow presentation action bridge, exact source/origin/correlation, developer
  tools, overlay and explicit connection configuration.
- [RuntimeHardening.qa.md](../../tests/Runtime/Runtime.Acceptance/RuntimeHardening.qa.md):
  numbered human UI/API procedure and evidence boundaries for the QA stage.
- [Runtime.Acceptance.csproj](../../tests/Runtime/Runtime.Acceptance/Runtime.Acceptance.csproj):
  .NET 10/xUnit project modeled on Runtime.Tests, Reqnroll.xUnit 3.3.4 restored
  through the configured NuGet source. No production references until bindings
  select their public boundary. Register it in MyShell.slnx during integration;
  this stage was scoped to this artifact and tests/Runtime/Runtime.Acceptance only.

## Criterion and boundary mapping

| Criteria | Acceptance coverage | Verification boundary |
| --- | --- | --- |
| AC-1..8 | RH01..04, RH10..11, RH14 | Public runtime registry, real release folder, HTTP/SSE; browser for visibility/fallback |
| AC-10..11 | RH13, RH16 | Browser bridge/view-model action boundary; backend capability transport kept separate |
| AC-12..14 | RH17 | Existing shell browser suite plus developer-tool history |
| AC-15..16 | RH13..15 | Authenticated public runtime, controllable capability/fault widget, ordinary trusted HTTPS |
| AC-19 | RH05..08 | Actual SQLite reopen plus container ownership/cache integration; edge fakes for interrupted operations |
| AC-20 | RH02, RH09 | Public installation identity/allocation, real Podman distinct-port routing |
| AC-21 | RH10..12 | Observable release-source, probe and subscriber seams plus public SSE; real browser fallback |
| AC-22 | All runtime scenarios plus architecture gates | Domain invariants, CRAP, DRY, dependencies and critical mutation tests |

RH tags are stable scenario-family identifiers, not new feature scope. Calculator
AC-9/stateless arithmetic is owned by its separate pipeline. Preserve AC-17's
fresh full checks and AC-18's explicit development launch connection; this stage
does not assert the baseline launch smoke has been rerun.

## Concrete implementation details for coder

- Persist runtime-owned SQLite installation/ownership/address/recovery metadata;
  never widget/user state. Persist intent before effects; keep validated cache
  until uninstall. Opaque runtime and installation identities survive restart.
- Origin is allocated per installation beneath the configured development domain,
  covered by the existing certificate. Container identities are independent of
  widget/folder names. Each release declares internal port and readiness/manifest
  paths; Podman allocates loopback host ports. No production spike default.
- Duplicate identity rejection leaves the accepted install untouched, including
  when the rejected folder is removed. For simultaneous publications either may
  win, but exactly one is accepted; no ordering requirement is introduced.
- Reuse/probe known owned containers. Keep deliberately stopped existing ones
  unavailable; do not restart. Recreate a missing container only for a still
  approved install from validated cache; preserve installation identity/origin.
  Missing/invalid cache fails visibly. Entire-folder withdrawal means uninstall,
  while missing files within an existing folder remain partial-release errors.
- Delete only resources proven owned by the durable runtime identity. A stored
  reference or a matching name alone is insufficient ownership. Record cleanup
  failures durably enough for next-start reconciliation and never restore removed
  contributions merely because cleanup failed.
- Folder watcher with debounce and five-second safety rescan; independent
  discovery/removal, bounded install/health work. Examples use 24 widgets, three
  internal ports and configured concurrency four; those are fixtures, not product
  capacity limits. Slow subscribers coalesce to the latest snapshot within bounded
  queues; disconnect cancellation releases the subscription. No per-client timer
  for live change detection; existing five-second browser fallback remains.
- Public expected failures use typed outcomes mapped to ProblemDetails. Closed
  lifecycle variants/value objects and pure transitions govern the domain;
  infrastructure and host depend inward. Share explicit versioned contract types
  for release/manifest/registry and mirror closed projections in TypeScript. Keep
  Program thin. Structural quality is verified by architecture gates, not fabricated
  Gherkin containing class/table/route names.
- Presentation commands are declared under their view and invoke its view model.
  Backend capabilities are separate declarations. No view/backend target union.
  Exact frame+origin checks, declared action allow-list, versioned correlated
  acknowledgements and three-second default deadline follow the shared design.
  Unknown outcome never queues/retries; cancellation after dispatch cannot prove
  lack of effect. Cancelled callers may have no response, so record that outcome
  diagnostically. Before-dispatch cancellation must prove delayed absence of effect.

## Stage verification

Executed before handoff:

1. `dotnet add tests/Runtime/Runtime.Acceptance/Runtime.Acceptance.csproj package Reqnroll.xUnit`
   restored Reqnroll.xUnit 3.3.4 successfully.
2. `dotnet build tests/Runtime/Runtime.Acceptance/Runtime.Acceptance.csproj --no-restore`
   generated Gherkin tests and built with zero warnings and zero errors.
3. `dotnet test tests/Runtime/Runtime.Acceptance/Runtime.Acceptance.csproj --no-build --list-tests`
   discovered 75 generated scenario cases after final scenario edits. This is
   discovery, not scenario execution.
4. Relative links in this handoff and the QA procedure all resolved to existing
   local files. Reqnroll-generated `*.feature.cs` files are build artifacts ignored
   by the acceptance project's local `.gitignore`.

No bindings exist, no behavior test has run and no red behavior step is claimed.
Final build/discovery completed after all scenario edits. The existing dated
baseline is retained evidence only; it does not prove new hardening behavior.
Coder should add one meaningful failing public-behavior binding/test at a time,
then implement and run it. Keep the already-fixed arbitrary-folder regression;
do not reintroduce its defect to manufacture red evidence. Full runtime gauntlet
continues with Cleaner, Architect, Hardener (lifecycle/release validation at unit
and acceptance seams), then executable QA with fresh dated evidence.
