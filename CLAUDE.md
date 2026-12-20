# TrainingHub

TrainingHub teaches Domain-Driven Design (DDD) by implementing the same use cases in two ways.
Both stacks share the domain model. The comparison is how each application organizes the work.

| | Classic DDD with Application Services | DDD with CQRS |
|---|---|---|
| Source | `src/DDD` | `src/DDDWithCqrs` |
| Host | `TrainingHub.DDD.Host` | `TrainingHub.DDDWithCqrs.Host` |
| Write | The controller calls a method on an Application Service. | The controller dispatches a command to a handler in Application. |
| Read | A retrieval method on the service asks a repository a named question and returns a DTO or page. | A query handler in Infrastructure projects the requested data into a DTO or page. |

Implement each new use case in both stacks. Keep the business decision in the shared domain
and preserve the two orchestration styles. Keep command and query dispatch in
the CQRS stack. Both stacks dispatch events and expose the same HTTP behavior.

Prefer the smallest design that expresses the business rule, protects it
under concurrent use and can be explained to a reader. Propose a design change before implementing
it when it changes an accepted decision or introduces a new architectural choice.

Converse with the user in French by default, including progress updates, questions,
reviews and examples. Keep the English terms from the [Ubiquitous Language](docs/strategic-design/ubiquitous-language.md)
in French sentences. For example, “Le Trainer peut refuser un Enrollment avant la première
Occurrence de la Session.” Use the glossary's business terms in prose and exact identifiers
when discussing code. Follow an explicit request to switch languages.

Write code, documentation, tests, commits and GitHub content in
American English. Localized resources use their target languages.

## Mandatory Agent Initialization Protocol

### 1. Scope

Every lead agent and subagent must complete this protocol each time it starts, resumes,
or receives a new assignment, regardless of role, specialization, or task size. Complete
it before analyzing requirements, designing a solution, reviewing code, or making changes.
Reading this section in both guides is part of the same initialization.

### 2. Read the repository guidance

Read the following files in full, in this order, from the checkout assigned to you.

1. `README.md` at the repository root.
2. `CLAUDE.md` at the repository root.
3. `AGENTS.md` at the repository root.
4. Every Markdown file under `.claude/`, including all subdirectories.
5. Every Markdown file under `.agents/`, including all subdirectories.
6. Every `AGENTS.md` and `CLAUDE.md` that applies to the directories your assignment covers.

### 3. Reload every skill

After reading the documentation, discover every skill under both `.claude/skills/` and
`.agents/skills/`. Reread every `SKILL.md` in full, including entries that point to a
shared procedure. Follow each skill's references and read all supporting files,
additional instructions, and skill dependencies. Resolve relative paths from the
file that contains the link.

Every role reads the entire collection. Apply the workflows relevant to your assignment.
A file listing, a previous reading, or another agent's summary cannot replace reading
the files yourself.

### 4. Report initialization

Before starting the assignment, send the following report to the coordinating agent.
The lead agent keeps the same report and makes it available to the user on request.

- List every document you read by repository path.
- List every skill you loaded and the path of each entry you read.
- Summarize the conventions that govern your assignment.
- Identify missing or inaccessible files, conflicting instructions, and any reading
  you could not complete.

Only claim to have read material you actually reviewed. If a file is truncated,
read the remaining sections before marking it complete.

### 5. Coordinate delegated work

Repeat this protocol in every delegation, including reactivations and reassignments.
Review each agent's report against the files in its checkout and verify completion
before that agent starts its assignment. Resolve conflicting interpretations across
parallel assignments so every agent applies the same project conventions.

### 6. Restore context

If context is lost or compacted, reload the instructions needed for the current
assignment before continuing. If the documentation changes during the work, reread
the affected files and references and update the initialization report.

## Before editing

1. Review the relevant sections of README.md and docs/strategic-design/. Identify the actor, the
   context, the business operation and what must remain true after it. Use the
   [business glossary](docs/strategic-design/ubiquitous-language.md) to distinguish terms such as training,
   session and occurrence before reading the code.
2. Follow docs/adr/README.md to the relevant decisions, including amendments and replacements.
   Accepted decisions govern the code. A proposal describes possible work. A conflicting
   implementation is a defect unless a later decision changes the rule.
3. Check docs/functional/ for the rule ID, status and evidence. If rules conflict, give a concrete
   example, explain the choices and ask for the missing business decision before encoding it.
4. Read the matching rules in tests/TrainingHub.Architecture.Tests/Rules/ and the closest
   implementation in both stacks. Check the working tree for user changes.
5. Consult the relevant sections of the [engineering reference](.claude/references/engineering.md)
   for commands, CI, registration, HTTP, localization, observability, C# style and documentation.
   Read its Git and GitHub section before any commit, push or pull request. Respect the user's scope.

## Context map

| Context | Aggregates | Domain services | Persists through |
|---|---|---|---|
| **Catalog** | `Trainer`, `Training` | `TrainingTransferDomainService` | `TrainingContext`, `IUnitOfWork` |
| **Scheduling** | `TrainingSession`, `TrainerCalendar`, `Enrollment`, `AttendanceSheet` | `TrainingSessionPlanningDomainService`, `EnrollmentDomainService` | `SchedulingDbContext`, `ISchedulingUnitOfWork` |

A training describes an offer. A session owns its schedule, actual price and seats. A
`TrainingOccurrence` changes through its session. The shared Identity store holds accounts. `UserId` names an account,
and Scheduling has its own `TrainerId`. Keep the shared domain in `src/Shared/<Context>`. The empty
stack-specific domain projects document a deliberate choice.

Catalog and Scheduling each own a unit of work and outbox. Identity has its own
`TrainingIdentityDbContext` in Shared Infrastructure, shares the default schema with Catalog
and uses the Catalog outbox for account facts. Scheduling has its own schema. Never reference another context's model,
query its tables or create a foreign key across schemas. Ask for facts through neutral application
ports. An aggregate reaches a fact through its own domain port and makes the decision itself.

## Domain rules

- Give each invariant one owner. A value validates itself, an entity guards its lifecycle and the
  root guards changes across its aggregate. Use a recorded domain service for a decision with no
  single owner. Application services coordinate loading, calling and saving.
- Before accepting a primitive, ask what it means. A distinct business value with constraints,
  equality or behavior deserves a value object. Use typed identifiers for identity. Preserve
  primitives at contract boundaries and where an ADR requires them. Avoid wrappers with no meaning.
- Use private constructors, immutable value objects, value equality and factories returning
  `Result<T>`. Keep mutable collections private behind read-only views. Expose business verbs.
- Apply Railway Oriented Programming to every public business method. Replace a proposed
  `void` with `Result`, including for an action whose only effect is recording an event.
  A method that always succeeds returns `Result.Success()`, as in `Trainer.MarkForDeletion`.
  A value-producing operation returns `Result<T>` with the value on success or the collection
  of errors on failure. Wrap asynchronous answers in `Task`. Keep error codes with the aggregate.
- `private` and `protected` helpers may return `void`, as `AddDomainEvent` does.
  ADR 0130 also requires `Result` for `internal` mutations on aggregate roots.
- Return or handle every result. Use `Bind` for the next operation, `Match` or `MatchAsync`
  to produce an answer and `Switch` for effects. Save only on success. Never drop a result
  inside `Tap`. Use it for an effect that cannot fail, such as assigning a validated value.
  Name locals `result` or end their names in `Result`.
- Keep entity changes behind their root. Check the existing factory and retrieval contracts
  before revising them (ADRs 0129 and 0130). Do not copy technical callback signatures into
  business methods.
- Read time once in the application and pass `DateTimeOffset now` to the domain. Test exact limits.
- Dispatch domain events within the transaction. Handlers never commit. Publish integration facts
  through the owning unit of work's outbox. Keep confidential notes out of those facts.

## Application and persistence

- **Classic DDD (ADR 0129).** Application Services return `Result<Guid>` for Create, Enroll and Plan, including the
  occurrence ID for `PlanOccurrenceAsync`. Other writes return `Result`. Wrap asynchronous answers
  in `Task`. Reads return the requested data in the established shape.
- **DDD with CQRS.** Commands that create a resource for a 201 response carry its ID.
  Every command has a validator and answers a bare `Result`. Keep command
  handlers in Application and read-only query handlers in Infrastructure. Read back through a query.
  Every CQRS query must return a DTO or a list or page of DTOs. Never expose an aggregate
  or domain entity, even inside a DTO. Check the message and its handler together.
- Both stacks share Scheduling's `OwnTrainingSessionChange`, `EnrollmentChange` and
  `AttendanceChange` workflows. Reuse their ownership, load and save logic where applicable.
  Opening a sheet is idempotent by occurrence. The domain generates its ID and both hosts return 204.
- Keep HTTP contracts at the boundary. Preserve ownership checks, 404 concealment, version checks,
  201 with Location where a creation returns an ID and RFC 7807 failures. Regenerate clients after API changes.
- Map by shape. Convert a scalar, flatten flat values with `ComplexProperty`, use `ComplexCollection`
  for flat value collections in JSON and private `Stored*` shapes for nested value documents.
  Rebuild through domain factories. No `OwnsOne`, `OwnsMany` or constructor added solely for EF Core.
  Generate migrations for the owning context alone.

## Choose the relevant skills

| Task | Skill under .claude/skills/ |
|---|---|
| Model or review a business concept | traininghub-domain |
| Add a use case across both stacks | traininghub-use-case |
| Check a rule across transitions, transactions or workers | traininghub-invariants |
| Map, migrate or query data | traininghub-persistence |
| Change Blazor or translations | traininghub-ui |
| Record or revise an architectural decision | traininghub-adr |
| Check the evidence for a change before delivery | traininghub-verification |
| Preserve behavior during a C# refactoring | csharp-refactoring |
| Investigate query performance | optimizing-ef-core-queries |
| Design a screen | frontend-design |

After initialization, use this table to select the workflows to apply. For UI work, apply
traininghub-ui before frontend-design. For query tuning, apply traininghub-persistence before
optimizing-ef-core-queries.
Local TrainingHub decisions take precedence over generic advice. Keep vendored skills unchanged.
The [plugin guide](.claude/references/plugins.md) covers setup, prerequisites and data boundaries.

## Before delivery

- When committing for Maxime Poulain, use his Outlook Belgium address for both Git identities.
  Never add his alternate address as a co-author. Follow the [commit checks](.claude/references/engineering.md#commits).
- Document new and changed business rules with stable functional IDs and test evidence.
  Check affected invariants in bounded contexts and event storming, even when no domain type
  changes. Keep the context map, glossary, README graph and module documentation in sync.
- A new architectural decision needs an ADR, its index row and an executable rule or a documented
  exception. Prove a new rule catches a compiling violation. Preserve merged ADR bodies.
- Use AwesomeAssertions, bUnit for screens and the shared HTTP TestKit for both hosts.
  Keep account text in `AccountResources` and resolve notification language per recipient (ADR 0158).
  Ship screen text in English, French and Russian. Never edit generated clients by hand.
- For code changes verify a clean Release build with zero warnings and run the relevant suites.
  Report what passed, failed or could not run, and why. Distinguish evidence from assumptions.
