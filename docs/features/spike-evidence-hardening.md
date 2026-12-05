# Spike evidence hardening

Status: Developed — 2026-12-05.

The owner supplied a review requesting corrected claims, stronger checks and
fresh reproducible evidence. This preserves the existing architecture scope.

- EH-1: A stopped widget rejected before dispatch returns 409 without queuing. A request handed to a slow widget may commit after timeout; report its outcome as unknown, never as confirmed non-execution.
- EH-2: After a widget-frame control attempt is blocked, independently query authenticated runtime state after a poll interval and verify its peer remains ready.
- EH-3: Native command cancellation checks the launched process and its child have exited.
- EH-4: Preserve dated TRX, browser screenshots and source SHA-256 manifests; verify the source manifest still matches after execution.
- EH-5: Document partial/unverified criteria: runtime request-abort propagation, cleanup under injected failure, Podman Desktop independence, and widget-declared contributions. Coverage is supplementary, not feasibility evidence.

Test seams remain public runtime/widget HTTP, native subprocess lifecycle, real
browser security boundaries and artifact provenance. No production framework is
introduced. Existing trusted development certificate reuse remains unchanged.

## Evidence

All 34 .NET cases pass (11 native, 16 browser-runtime, 7 ecosystem), along with
five isolated shell UI checks and the TypeScript build. The slow-widget regression
failed with 409 before the fix, then passed with 504 and a verified late commit.
The shell regression similarly failed before its unknown-outcome warning existed.
Cross-origin state reread and parent/child process-exit checks pass.

[Dated evidence and screenshots](../../TestResults/2026-12-05/review-052025/README.md).
The bundle retains TRX, logs, two screenshots, a 66-file source/build-input
snapshot, SHA-256 hashes and tool versions. All source hashes matched after the
run. CRAP threshold 30 passes. No Git commit is claimed.

Runtime request-abort propagation, failure-injected cleanup and Podman Desktop
absence are explicitly partial/unverified in their original specifications.
The shell tests prove fixed-control availability, not declarative contributions.
