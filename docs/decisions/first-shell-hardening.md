# First shell hardening design

Status: implementation design — 2026-12-05. Governing intent:
[Backend Engineering Standards](../vault/Backend%20Engineering%20Standards.md),
[Widget Presentations](../vault/Widget%20Presentations.md) and the
[feature specification](../features/first-shell-scenario.md).

The owner asked us to exercise engineering judgment rather than seek approval for
routine implementation decisions. The choices below implement the agreed direction;
they are recorded as engineering decisions, not invented owner quotations. The
original requirement to use professional judgment does not authorize unrelated
features. Changes to user intent still require discussion.

## Responsibilities and dependencies

- Widget.Contracts: versioned transport declarations shared by manifests, release
  descriptors and packaging. No HTTP, filesystem, container or UI implementation.
- Calculator.Domain: pure evaluation with typed success/error results. Calculator
  host maps its capability over HTTP; no server-side interaction/user state.
- Calculator presentation: an independently testable view model owns keypad state
  and commands, invokes an evaluation-service interface and publishes render state.
  The HTML adapter binds controls and display; replacing it preserves view logic
  and domain behavior.
- Runtime.Domain: closed lifecycle states, validated identities/addresses and pure
  transitions/decisions. Ports for execution, persistence, release source, staging,
  readiness and change subscription. No ASP.NET, Podman CLI or SQLite types.
- Runtime.Infrastructure: concrete Podman, SQLite, filesystem and HTTP adapters.
- Runtime host: validated options, named middleware and thin Add*/Map* composition.
- Shell presentation: typed registry projections, view model and acknowledged
  command bridge; React renders/binds its state.

Dependencies point from hosts/adapters inward to domain/contracts. Runtime code
never references a calculator project or spike project. Calculator domain never
references runtime or web infrastructure. DTOs are converted to domain types at
the seam; lifecycle DTOs are discriminated unions mirrored in TypeScript.

## Commands and service capabilities

Presentation commands belong to the view model. A view contribution declares
its named commands; the shell invokes an action that the presentation binds to its
view model. This is not a view-versus-backend command target union. View models
call domain services when needed. Backend capabilities are declared separately
and remain usable without presentation.

The bridge uses a versioned command message with command/request identity and a
correlated acknowledgement. Verify source window and exact origin in both
directions, never pass the runtime credential to a frame, reject undeclared
commands, and disable commands without a matching open ready view. A dispatched
command without acknowledgement before the configured deadline has unknown
outcome and is never automatically retried. Initial default deadline: three seconds.

Calculator Evaluate accepts left operand, operator and right operand. Decimal
operands/results use invariant decimal strings at the HTTP seam, avoiding silent
JavaScript number precision loss. Domain results distinguish invalid operand,
invalid operation, division by zero and overflow. HTTP errors become ProblemDetails
with stable codes. Clear updates only the addressed presentation's view model.

## Durable execution ownership and allocation

SQLite holds runtime operational metadata only: stable runtime identity,
installation identities, release identity/hash/cache location, allocation,
container/image ownership and recovery/lifecycle records. It is not widget/user
storage. Persist intent before external effects and retain enough state to recover
an interrupted operation. Keep a validated cached release until uninstall.

Allocate opaque installation/container identities, independent of folder names
and widget ids. A release declares its internal HTTP port and readiness/manifest
paths; Podman chooses an available loopback host port. Persist the assigned
endpoint. Allocate a unique installation hostname beneath the configured local
domain, covered by the existing trusted development certificate. Reject duplicate
widget identities across folders without altering the existing installation.

At startup:

1. Compare persisted installations, approved folders and containers with this
   runtime's exact ownership label.
2. Reuse and probe matching known containers. Preserve an existing stopped
   container as unavailable; do not restart a deliberate stop merely to reconcile.
3. Recreate a missing container only while its release remains approved and a
   validated cached archive is available. Otherwise record an actionable failure.
4. A release folder removed while offline means uninstall, not repair.
5. Remove orphan containers/tags carrying this runtime's ownership identity and
   absent from its catalog. Never adopt, stop or prune unrelated resources.

Do not implement version updates in this slice. Separate widget, release and
installation identity so later replacement does not require redesigning ownership.
The Podman connection is required configuration; `myshell-spike` may be supplied
explicitly by development launch tooling, never a production fallback.

## Notifications and resource bounds

Use filesystem notifications with debounce plus a five-second rescan safety net.
The existing five-second browser polling fallback remains. Registry subscribers
receive changes through bounded channels; slow subscribers coalesce to the latest
snapshot. SSE does not poll on a timer per client. Cancellation unregisters and
releases a subscriber. There is no per-user domain state in these transport queues.

Bound simultaneous installation/health operations. Probe health through an
explicit scheduler with concurrency limits/backoff, not a timer per user. Folder
discovery/removal must not wait for another widget's readiness deadline. Preserve
the original 60-second readiness and seven/twelve-second removal targets for the
verified local scenario.

## Verification

Retain the passing baseline tests where behavior remains valid. Replace superseded
shared-state/keypad HTTP tests with stateless capability and presentation-isolation
tests. New behavior starts with a meaningful failing test; compilation/setup
failures do not count. Preserve the already-fixed arbitrary-folder regression.

Runtime uses the full gauntlet; calculator uses the light path plus focused
mutation testing of evaluation. Runtime critical mutation targets are lifecycle
transitions and release validation, at unit and acceptance seams. Also run DRY,
CRAP <= 30, dependency checks/property tests, TypeScript build, isolated browser
checks and the real trusted-HTTPS/Podman scenario. Keep dated evidence; never alter
certificate trust or clean up resources outside test ownership.
