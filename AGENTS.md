# TrainingHub for Codex

TrainingHub teaches Domain-Driven Design through two implementations of the same use cases.
One domain model serves both. Keep the two application styles visible to a reader.

| | Classic DDD | DDD with CQRS |
|---|---|---|
| Entry point | [src/DDD](src/DDD/AGENTS.md) | [src/DDDWithCqrs](src/DDDWithCqrs/AGENTS.md) |
| Write | Application Service method | Command and handler |
| Read | Service retrieval method over a named repository operation | Query handler projecting a DTO |
| Creation | The service returns `Result<Guid>` | The command carries its ID and returns `Result` |

## Start with the business question

1. Read the relevant [README](README.md) sections, [strategic design](docs/strategic-design/README.md)
   and [functional rules](docs/functional/README.md). Name the actor, context and invariant.
   Catalog owns the offer. Scheduling owns the dated session, its actual price and seats.
2. Follow the [ADR index](docs/adr/README.md) through amendments and replacements. Check the
   corresponding architecture tests and the closest use case in each stack. Distinguish proposed
   work from implemented rules. If two rules conflict, give a concrete example and clarify the
   business choice before implementing it.
3. Read the local guides below for the files you touch, including when starting at the root.
   Use the [engineering reference](.claude/references/engineering.md) for detailed conventions.
   Explain any new architectural choice and its trade-offs before implementing it.

## Choose a workflow

- [Shared domain and EF Core](src/Shared/AGENTS.md) — use `$traininghub-domain` for behavior,
  `$traininghub-invariants` for transitions and races, and `$traininghub-persistence` for storage.
- [Classic DDD](src/DDD/AGENTS.md) and [CQRS](src/DDDWithCqrs/AGENTS.md) — use
  `$traininghub-use-case` for both paths. Preserve their HTTP behavior and keep business decisions
  in the shared domain. Leave stack-specific domain projects empty.
- [Blazor and translations](src/Web/AGENTS.md) — use `$traininghub-ui` before `$frontend-design`.
- [Decisions and documentation](docs/AGENTS.md) — use `$traininghub-adr` for design decisions.
- [Tests and delivery](tests/AGENTS.md) — use `$traininghub-verification` to choose evidence.
- Use `$csharp-refactoring` for a behavior-preserving refactoring. For SQL performance use
  `$optimizing-ef-core-queries` after the project persistence skill.

The [Codex skills](.agents/skills/) point to [shared instructions](.claude/skills/). Read the
corresponding SKILL.md there directly if discovery is unavailable. Keep project guidance ahead
of generic advice. Preserve vendored skills and their licenses.

## Delivery

Answer in the user's language. Use American English for code, documentation, tests, Git and
GitHub. Keep localized content in its target language. Report the tests that actually ran,
unverified cases and any unresolved decision.

Keep every Codex pull request at exactly one commit. Before opening it and on every update,
squash any additional commits and rewrite the subject and body to describe the entire change.
Follow the [pull request workflow](.claude/references/engineering.md#pull-requests), including
the explicit lease on updates and the final commit count check on GitHub.
