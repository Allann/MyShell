# Project ground rules

These rules apply to all work in this repository. Follow the local
[feature-delivery skill](.agents/skills/feature-delivery/SKILL.md) for feature work.

The project's single goal is described in [the vault's Project Goal](docs/vault/Project%20Goal.md).
Every proposed feature and architectural choice must explain how it advances that
goal. Existing projects are reference material, not authorities for this project.
Clarify the foundation before detailed usage and operational questions. Framework
choices remain open until the concepts and their requirements are understood.

1. **Understand before building.** Grill the user about every new feature, one
   question at a time, with a recommended answer. Explore the existing project
   for facts. Resolve purpose, scope, behavior, edge cases, and acceptance
   criteria until the user explicitly confirms shared understanding. Then record
   the agreed feature in `docs/features/<feature-slug>.md` before implementation.
   Reopen discussion if a material ambiguity or scope change emerges.
2. **Test before implementation.** Start from the agreed acceptance criteria and
   agreed public test boundaries. For each behavior, write and run a meaningful
   failing test, then write the minimum production code to pass it. All new or
   changed code must have relevant test coverage; bug fixes start with a failing
   regression test. Run the relevant suite after changes. Never claim unrun tests
   passed or mark a feature complete with failing or blocked required checks.
3. **Document use as features develop.** Maintain practical usage guides in the
   local Obsidian vault at `docs/vault`. Update guides alongside working feature
   increments and behavior changes, and link them from `docs/vault/Usage Index.md`.
   Describe verified behavior; clearly distinguish anything still planned.
4. **Keep the vault authoritative.** Read relevant vault notes before work. Update
   them in the same task whenever a decision, correction, status change, or
   conflict arises. Reconcile affected notes and specifications using explicit
   user decisions and verified evidence. Never treat implementation drift as
   approval to change intent. If intent is unclear, record the conflict, ask one
   focused question, and pause dependent work. Replace stale summaries; link to
   canonical notes instead of duplicating them. Before finishing, check that
   affected notes, links, statuses, specifications, and actual behavior agree.

Preserve superseded decisions and options with strikethrough or an ADR rather
than deleting their history, as required by `docs/vault/Vault Maintenance.md`.

Keep vault notes as concise, linked summaries arranged around
`docs/vault/Ecosystem Map.md`. Give notes `status` and `status_date` properties;
use the vocabulary in `docs/vault/Status Guide.md` and update the date when status
changes. Distinguish discussed concepts from agreed, developed, or deployed work.

Documentation-only changes require review of content and links, not invented
application tests. These instructions do not select a language or test framework;
choose those with the project when implementation begins.
