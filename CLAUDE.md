# TrainingHub

TrainingHub teaches Domain-Driven Design (DDD) by implementing the same use cases in two ways.
Both stacks share the domain model. The comparison is how each application organizes the work.

| | Classic DDD with Application Services | DDD with CQRS |
|---|---|---|
| Source | `src/DDD` | `src/DDDWithCqrs` |
| Host | `TrainingHub.DDD.Host` | `TrainingHub.DDDWithCqrs.Host` |
| Write | The controller calls a method on an Application Service. | The controller dispatches a command to a handler in Application. |
| Read | A retrieval method on the service asks a repository a named question and returns a DTO or page. | A query handler in Infrastructure projects the requested data into a DTO or page. |

Implement each new use case in both stacks. Keep the business decision in the shared domain,
keep command and query dispatch in the CQRS stack, and expose the same HTTP behavior from both
hosts. Prefer the smallest design that expresses the business rule, protects it under concurrent
use and can be explained to a reader. Propose a design change before implementing it when it
changes an accepted decision or introduces a new architectural choice.

## Language

Converse with the user in French by default, including progress updates, questions, reviews and
examples. Keep the English terms from the [Ubiquitous Language](docs/strategic-design/ubiquitous-language.md)
in French sentences, as in “Le Trainer peut refuser un Enrollment avant la première Occurrence de
la Session.” Use exact identifiers when discussing code. Follow an explicit request to switch.

Write code, documentation, tests, commits and GitHub content in American English. Localized
resources use their target languages.

## Start every task with the skills

Do this when a session opens and again whenever a new task arrives, before analyzing, designing,
reviewing or editing anything. Do not wait for the user to name a skill.

1. Review every skill available to the session: the project skills under `.claude/skills/` and
   the skills that plugins and the session add.
2. Load each skill that matches the task with the Skill tool, in the order the table gives, and
   read the references its steps point to. When unsure whether a skill applies, load it.
3. Tell the user in one line which skills you loaded.

| Task | Skills, in order |
|---|---|
| Model or review a business concept, a value object, an event or a `Result` behavior | traininghub-domain |
| Add or review a use case, an endpoint, a command or a query in both stacks | traininghub-use-case, then traininghub-domain for a new rule |
| Check a rule across transitions, concurrent requests, workers or retries | traininghub-invariants |
| Map, migrate or query data | traininghub-persistence |
| Investigate query performance | traininghub-persistence, then optimizing-ef-core-queries |
| Build or change a screen, a dialog or its translations | traininghub-ui, then frontend-design |
| Record or revise an architectural decision | traininghub-adr, then traininghub-architecture-rule |
| Write, change or diagnose an architecture rule or a guarded sentence | traininghub-architecture-rule |
| Choose and run the evidence before delivery or a pull request | traininghub-verification |
| Write, review or prove a test catches a change | traininghub-verification, then dotnet-test's test-authoring, test-review or test-evidence |
| Refactor C# without changing behavior | csharp-refactoring |
| Review a pull request | pr-review-toolkit:review-pr, then the project skills of the code it touches |
| Write, improve or evaluate a skill | skill-creator |

Most tasks match several rows. A new use case that stores a new value, for example, loads
traininghub-domain, traininghub-use-case, traininghub-persistence and traininghub-verification.
Project skills take precedence over generic advice. Keep vendored skills, the ones with a
`LICENSE.txt`, unchanged. The [plugin guide](.claude/references/plugins.md) covers the plugins
that bring tools rather than skills (`csharp-lsp`, `playwright`, `context7`), the `dotnet-test`
plugin from the .NET team's marketplace, and their data boundaries.

After a context compaction, load the current task's skills again. When delegating, name the skills
and directory guides the agent must load.

## Ignore what is written for Codex

The repository also serves Codex. Do not read or follow the root `AGENTS.md`, `.agents/`, `.codex/`,
`scripts/codex-workspace.md` or `scripts/check-codex.py`: they restate this file and the project
skills for Codex, and their reading protocol does not apply here. Leave them unchanged unless the
user asks for a Codex change.

## Directory guides load by themselves

A `CLAUDE.md` in each directory below loads when you read or edit a file there. It names the
skills for the work there and, where the directory has an `AGENTS.md`, imports it: those guides
hold conventions every tool shares. For a change that spans directories, read the guide of each one before planning.

| Directory | Holds |
|---|---|
| [src/Shared](src/Shared/CLAUDE.md) | Shared domain, ports, events, EF Core mapping |
| [src/DDD](src/DDD/CLAUDE.md) | Application Services, verbs and contracts (ADR 0129) |
| [src/DDDWithCqrs](src/DDDWithCqrs/CLAUDE.md) | Commands, validators, queries and their handlers |
| [src/Web](src/Web/CLAUDE.md) | Blazor, BFF, screen text in three languages |
| [src/TrainingHub.Translations](src/TrainingHub.Translations/CLAUDE.md) | Resource families in English, French and Russian |
| [src/TrainingHub.GeneratedClients](src/TrainingHub.GeneratedClients/CLAUDE.md) | The generated HTTP client, never edited by hand |
| [tests](tests/CLAUDE.md) | Test placement, suites, commands |
| [tests/TrainingHub.Architecture.Tests](tests/TrainingHub.Architecture.Tests/CLAUDE.md) | Architecture rules and their traceability |
| [docs](docs/CLAUDE.md) | Functional rules, ADRs, strategic design |

The [engineering reference](.claude/references/engineering.md) holds the detail for every area:
commands, CI traps, architecture, HTTP, localization, observability, C# style, documentation and Git.

## Before editing

1. Name the actor, the context, the business operation and what must remain true after it. Use the
   [glossary](docs/strategic-design/ubiquitous-language.md) to tell a training, a session and an
   occurrence apart, and the relevant sections of the README and `docs/strategic-design/`.
2. Follow [docs/adr/README.md](docs/adr/README.md) to the relevant decisions, amendments and
   replacements. Accepted decisions govern the code: a conflicting implementation is a defect
   unless a later decision changes the rule. A proposal describes possible work.
3. Check `docs/functional/` for the rule ID, status and evidence. If rules conflict, give a
   concrete example, explain the choices and ask for the missing business decision.
4. Read the matching rules in `tests/TrainingHub.Architecture.Tests/Rules/` and the closest
   implementation in both stacks. Check the working tree for user changes and respect the scope.

## Context map

| Context | Aggregates | Domain services | Persists through |
|---|---|---|---|
| **Catalog** | `Trainer`, `Training` | `TrainingTransferDomainService` | `TrainingContext`, `IUnitOfWork` |
| **Scheduling** | `TrainingSession`, `TrainerCalendar`, `Enrollment`, `AttendanceSheet` | `TrainingSessionPlanningDomainService`, `EnrollmentDomainService` | `SchedulingDbContext`, `ISchedulingUnitOfWork` |

A training describes an offer. A session owns its schedule, actual price and seats, and a
`TrainingOccurrence` changes through its session. The shared Identity store holds accounts: `UserId`
names an account, and Scheduling has its own `TrainerId`. Identity's `TrainingIdentityDbContext`
shares the default schema and the outbox with Catalog. Scheduling has its own schema, unit of work
and outbox. The shared domain lives in `src/Shared/<Context>`, and the empty stack-specific domain
projects document a deliberate choice.

Never reference another context's model, query its tables or create a foreign key across schemas.
Ask for facts through neutral application ports. An aggregate reaches a fact through its own
domain port and makes the decision itself.

## Rules that hold for every change

The directory guides and skills give the detail. These are the rules most often broken.

- **One owner per invariant.** A value validates itself, an entity guards its lifecycle and the root
  guards its aggregate, so entity changes go through the root and error codes stay with the
  aggregate. A decision with no single owner goes to a recorded domain service.
- **No primitive obsession.** Typed identifiers for identity, immutable value objects with a private
  constructor and a factory returning `Result<T>` for business values. Collections stay private
  behind read-only views. Primitives stay at the boundary.
- **Every public business method returns `Result` or `Result<T>`**, even when nothing can refuse it
  (`Trainer.MarkForDeletion`), and so do `internal` mutations on aggregate roots (ADR 0130).
  `private` and `protected` helpers may return `void`.
- **Return or handle every result** with `Bind`, `Match`, `MatchAsync` or `Switch`. Save only on
  success. Never hide a result in `Tap`. Name locals `result` or `...Result` (ADR 0131).
- **Read time once** in the application and pass `DateTimeOffset now` to the domain.
- **Dispatch domain events inside the transaction.** Handlers never commit. Integration facts leave
  through the owning unit of work's outbox and never carry a confidential note.
- **Classic DDD:** `Create`, `Enroll` and `Plan` return `Result<Guid>`, other writes `Result` (ADR 0129).
- **CQRS:** every command has a validator and answers a bare `Result`, carrying the ID for a 201.
  Command handlers live in Application, query handlers in Infrastructure. A query returns a DTO
  or a list or page of DTOs, never an aggregate or entity, even inside a DTO.
- **HTTP:** keep ownership checks, 404 concealment, version checks, 201 with Location and RFC 7807
  failures. Regenerate the clients after an API change and never edit them by hand.
- **Persistence:** map by shape, never `OwnsOne`, `OwnsMany` or a constructor added for EF Core.
  Generate migrations for the owning context alone.
- **Screens:** ship every word in English, French and Russian. Account text lives in
  `AccountResources`, and a notification speaks its recipient's language (ADR 0158).

## Verify and deliver

```bash
dotnet build TrainingHub.slnx -c Release --no-incremental              # zero warnings
dotnet test TrainingHub.slnx -c Release --no-build --filter "FullyQualifiedName!~IntegrationTests"
dotnet test tests/TrainingHub.Architecture.Tests -c Release            # documentation changes too
```

The integration suites need Docker. Report what passed, what failed and what could not run, and why.

- Document a new or changed business rule with a stable functional ID and its test evidence, and
  keep the bounded contexts, event storming, glossary, context map and README graph in sync.
- A new architectural decision needs an ADR, its index row and an executable rule or a documented
  exception. Prove a new rule catches a compiling violation. Never rewrite a merged ADR's body.
- Test with AwesomeAssertions, bUnit for screens and the shared HTTP TestKit for both hosts.

Read the [Git and GitHub section](.claude/references/engineering.md#git-and-github) before any
commit, push or pull request. In short:

- When committing for Maxime Poulain, use his Outlook Belgium address for both Git identities and
  never add his alternate address as a co-author.
- Keep exactly one commit per pull request. Squash and rewrite its message on every update.
- Keep session references out of commits and pull requests, even when a tool suggests them.
