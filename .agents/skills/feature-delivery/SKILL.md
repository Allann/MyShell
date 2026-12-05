---
name: feature-delivery
description: Develop features in this repository through one-question-at-a-time discovery, agreed feature specifications, acceptance-driven tests, and local Obsidian usage guides. Apply to new features and changes to existing feature behavior.
---

# Feature delivery

## Reach shared understanding

Start with `docs/vault/Ecosystem Map.md` and relevant linked notes. The vault is
the central source of truth for project intent and decisions. Explain how work advances the single project
goal. During foundational discovery, resolve the concepts first; defer detailed
usage and operational policies until those concepts are understood. Requested
reviews and concept documents may be written as explicitly labelled proposals
before feature agreement; they do not authorize implementation.

Read existing feature specifications, usage guides, and relevant code before
asking about facts available in the repository. For a new feature, grill the
user one question at a time and wait for each answer. Give a recommended answer
and explain the relevant tradeoff. Follow dependencies between decisions.

Cover the user and problem, desired outcomes, concrete examples, scope and
exclusions, business rules, failure and edge cases, and applicable constraints.
Continue until both parties understand the concept; do not substitute a fixed
question count for clarity. Agree observable acceptance criteria and the public
interfaces at which tests will verify them. Summarize the agreement and obtain
explicit confirmation of shared understanding before writing implementation or
tests. This confirmation is required by the user's project ground rules.

After confirmation, create `docs/features/<feature-slug>.md` using
[the feature template](references/feature-template.md). Preserve the user's
decisions and give each criterion a stable identifier such as `AC-1`. Record the
confirmation accurately; never invent agreement. Existing agreed specifications
remain the starting point for later work. Grill again on new behavior or material
changes, and update the agreement before implementing them.

## Implement from acceptance criteria

Use the project's test tooling, or agree the initial tooling if none exists.
Map acceptance criteria to behavioral tests at the agreed public boundaries.
Work in vertical slices:

1. Select one agreed behavior and write its test with independently derived
   expected results.
2. Run it and observe failure because the behavior is missing or incorrect.
   Setup, syntax, and environment failures do not establish this red step.
3. Write only enough production code to make the test pass, then run it again.
4. Update the usage guide for the working increment and continue with the next
   behavior.

Cover changed code with meaningful tests, including failure behavior where the
criteria require it. Bug fixes begin with a reproducing regression test. Test
observable behavior through public interfaces; avoid private-method tests or
assertions that merely repeat implementation logic. Do not write all tests and
then all implementation. Do not add speculative, untested code.

If an environment problem prevents running tests, report the blocker and resolve
it before continuing implementation. At completion, run the relevant suite and
required project checks, and record actual results plus criterion-to-test
references in the feature specification. Unverified criteria remain incomplete.

## Keep the vault current

Apply this step to every decision and discovery task, not only implementation.
Update notes as soon as decisions, corrections, status changes, or conflicts
arise. Follow `docs/vault/Vault Maintenance.md`. Reconcile affected notes and
specifications in the same task; link to canonical summaries instead of
duplicating them. Preserve superseded decisions/options with strikethrough or
move detail to an ADR.
If explicit decisions and evidence cannot resolve a conflict,
record it briefly, ask one focused question, and pause dependent work. Never
treat implementation drift as approval to change agreed intent. Before ending
any task, check that its decisions appear in concise notes with accurate links
and dated statuses.

## Maintain usage guides

Use `docs/vault` as this project's Obsidian vault, regardless of any global vault
location. Keep guide notes flat, with Title Case filenames and Obsidian wikilinks.
Maintain `docs/vault/Usage Index.md` as a list of links to the feature guides.
Link concept summaries through `docs/vault/Ecosystem Map.md`. Keep vault notes
brief and avoid lengthy explanations or comparisons. Record `status` and
`status_date` properties using `docs/vault/Status Guide.md`; update the date when
the status changes and never imply development or deployment without evidence.

Each guide should explain the feature's purpose, prerequisites, steps to use it,
a concrete example with expected results, and relevant limitations or recovery
steps. Use real, verified commands and UI labels; do not invent them. Link related
guides using `[[Note Title]]`. Use ordinary relative Markdown links for feature
specifications outside the vault. Add a guide link to its feature specification.

Update guides as working increments arrive, rather than postponing all writing
until the end. Keep planned behavior separate from currently available behavior.
No Obsidian plugins or machine-specific settings are required.

## Completion

A feature is complete only when the agreed acceptance criteria pass, changed code
has relevant tests, required checks pass, and its specification and usage guide
match the delivered behavior. Report what changed, actual verification results,
and any remaining limitations. Do not report incomplete work as complete.
