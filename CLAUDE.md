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

## Mandatory Full-Content Reading Protocol

### Definition of reading

A document is considered read only when its entire textual
content has been presented to the language model and reviewed.

The following operations DO NOT constitute reading:

- Listing files or directories.
- Counting lines, words, bytes or tokens.
- Computing checksums or hashes.
- Loading files into a script or program.
- Searching for keywords or extracting selected passages.
- Reading summaries produced by scripts or other agents.
- Reading only headings, introductions or conclusions.
- Relying on previous sessions or prior knowledge.

### Exhaustive reading requirements

1. Read every required document from its first line to
   its last line.
2. Display the complete textual content to the model.
3. Split large documents into consecutive chunks.
4. Verify that no lines have been skipped.
5. Detect and recover from truncated tool outputs.
6. Read every referenced instruction and supporting document.
7. Never silently substitute selective reading for full reading.

### Context management

Context pressure, execution time, document size and token
efficiency do not authorize skipping required content.

If the complete initialization cannot fit within the available
context, report the limitation explicitly and identify which
documents remain unread.

Never declare initialization complete when required reading
is incomplete.

### Mandatory initialization report

Before implementation, report for every required document:

- Repository-relative path.
- Total line count.
- Reviewed line ranges.
- Reading status: COMPLETE, PARTIAL or NOT READ.
- Applicable mandatory instructions.
- Unresolved references or conflicting instructions.

### Subagents

Every subagent must independently follow this protocol.
The coordinating agent must verify each initialization report.

### Prohibited shortcuts

Never instruct a subagent to use selective reading, scripted
summaries or automated extraction as a substitute for the
mandatory full-content reading protocol.

### How to verify and maintain the report

Before implementation, the lead shares the report with the user and each subagent
sends its report to the lead. Use one row per required document. For an external
skill, use its source identifier. Record unknown counts explicitly.

| Path | Total lines | Reviewed lines (inclusive) | Status | Mandatory instructions | Gaps or conflicts |
|---|---:|---|---|---|---|
| Example.md | 120 | 1–40, 61–120 | PARTIAL | Verify both hosts | Lines 41–60 missing |

1. **Check each chunk.** Inspect the last complete line actually returned. Resume at
   the next line, retrieving any cut-off line in full. In the example, read lines
   41–60 before marking the document COMPLETE. Use NOT READ when no lines were reviewed.
2. **Restore context.** After context loss or compaction, reread the current assignment's
   instructions, skills and supporting references in full before continuing.
3. **Verify each delegation.** Compare the report with the required files and references
   in that agent's checkout. Check that the ranges cover every line of each file.
   Resolve omissions and conflicting interpretations before the agent starts work.
4. **Track changes.** When guidance changes, reopen the affected entries, reread the
   changed documents and affected references in full, and share the updated report
   before resuming work.

## Start every task with the skills

Apply the protocol above to every required guide, selected skill and supporting reference.
Include it in every delegation, including reassignments and resumed work.

Do this when a session opens and again whenever a new task arrives, before analyzing, designing,
reviewing or editing anything. Do not wait for the user to name a skill.

1. Review every skill available to the session: the project skills under `.claude/skills/` and
   the skills that plugins and the session add.
2. Load each skill that matches the task with the Skill tool, in the order the table gives, and
   read its entire entry and all supporting references. When unsure whether a skill applies,
   load it. Record each loaded skill and its source in the reading report.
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
skills for Codex. Apply the full-content reading protocol above to Claude's own required
materials, including shared directory guides imported below. Leave Codex files unchanged
unless the user asks for a Codex change.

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
| **Scheduling** | `TrainingSession`, `TrainerCalendar`, `Enrollment`, `AttendanceSheet`, `FeedbackSurvey`, `MakeUp`, `RoomClosure` | `TrainingSessionPlanningDomainService`, `EnrollmentDomainService` | `SchedulingDbContext`, `ISchedulingUnitOfWork` |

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
  behind read-only views. The application layer builds the value objects and handles their refusals,
  so no aggregate, entity or domain service takes a primitive, factories included (ADR 0188).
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
