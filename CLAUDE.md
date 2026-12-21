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

## Load the skills the task needs

The rules in this file apply to every task. A skill adds the procedure for one kind of task
and says when to open each of its references.

| When the task | Load from `.claude/skills/` |
|---|---|
| Adds or changes an operation of the hosts: a service method, command, query or endpoint | traininghub-use-case |
| Models or reviews a business rule, value, event or aggregate of the shared domain | traininghub-domain |
| Checks that a rule holds across transitions, concurrent requests, workers and retries | traininghub-invariants |
| Maps, migrates or queries stored data through EF Core | traininghub-persistence |
| Changes a Blazor screen, a dialog or a translation | traininghub-ui |
| Records, amends or questions an architectural decision | traininghub-adr |
| Chooses, runs or reports the evidence for a change | traininghub-verification |
| Restructures C# without changing behavior | csharp-refactoring |
| Tunes a query, once traininghub-persistence is loaded | optimizing-ef-core-queries |
| Designs a screen, once traininghub-ui is loaded | frontend-design |

- Load every skill the task matches before analyzing or editing, whether you lead the work or
  were delegated a part of it. A new use case usually needs four: traininghub-use-case,
  traininghub-domain, traininghub-persistence and traininghub-verification.
- Invoke a skill through the Skill tool. Claude Code restores an invoked skill after compaction
  but not a file you read, so reopen the references and decisions the current step depends on.
- Read the `AGENTS.md` of each directory you change. `src/Shared`, `src/DDD`, `src/DDDWithCqrs`,
  `src/Web`, `tests` and `docs` each hold one, and Claude Code does not load them by itself.
- When you delegate, name in the prompt the skills the agent must load, its checkout and its
  scope. The built-in Explore and Plan agents start without this file, so give them the rules
  they need. Settle shared contracts, ADR numbers and functional IDs before parallel agents edit.
- Name the skills and documents you loaded in your report. Claim only what you read.
- Before adding or renaming a skill, read [Maintain a shared skill](AGENTS.md#maintain-a-shared-skill).
  Codex reaches each procedure through its own entry under `.agents/skills/`.
- Local TrainingHub decisions take precedence over generic advice. Keep vendored skills unchanged.
  The [plugin guide](.claude/references/plugins.md) covers setup, prerequisites and data boundaries.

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
