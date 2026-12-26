# TrainingHub

TrainingHub teaches Domain-Driven Design (DDD) by implementing the same use cases in two stacks over
one shared domain. The comparison is how each application organizes the work.

| | Classic DDD with Application Services | DDD with CQRS |
|---|---|---|
| Code | `src/DDD`, `TrainingHub.DDD.Host` | `src/DDDWithCqrs`, `TrainingHub.DDDWithCqrs.Host` |
| Write | A controller calls an Application Service method. | A controller dispatches a command to a handler in Application. |
| Read | The service asks a repository a named question and returns a DTO or page. | A query handler in Infrastructure projects the data into a DTO or page. |

- Implement each new use case in both stacks, with the same HTTP behavior from both hosts. The
  business decision stays in the shared domain, command and query dispatch in the CQRS stack.
- Prefer the smallest design that expresses the business rule, protects it under concurrent use and
  can be explained to a reader.
- Propose a design change before implementing it when it changes an accepted decision or introduces
  a new architectural choice.

## Language

- **With the user:** French by default, progress updates, questions, reviews and examples included.
  Keep the English terms of the [Ubiquitous Language](docs/strategic-design/ubiquitous-language.md),
  as in “Le Trainer peut refuser un Enrollment avant la première Occurrence de la Session.” Use
  exact identifiers for code. Follow an explicit request to switch.
- **In the repository and on GitHub:** American English for code, documentation, tests, commits and
  pull requests. Localized resources use their target languages.

## Start every task with its skills

Do this when a session opens and again for every new task, before analyzing, designing, reviewing or
editing. A question or an analysis is a task too. Do not wait for the user to name a skill.

1. Review every available skill: the project's in `.claude/skills/`, then plugin and session skills.
2. Let the table decide which skills load, not your own estimate of need. With the Skill tool, load
   those of every row the task touches, in the order given, and any other available skill that
   matches. In doubt, load.
3. Read each loaded skill in full, plugin and vendored ones included: its `SKILL.md`, every file in
   its `references/` and any guide it tells you to read in full. You cannot judge what an unread
   file would have changed. When a skill says when to use a reference, that tells you where it
   applies, never that you may skip it.
4. Before your first conclusion, list the loaded skills with their source and the files read with
   their line counts, and name every file of those skills you did not read in full.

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
| Fix a bug the user reports | traininghub-issue, then the rows of the code it touches, then traininghub-verification |
| Refactor C# without changing behavior | csharp-refactoring |
| Review a pull request | pr-review-toolkit:review-pr, then the project skills of the code it touches |
| Write, rewrite, split or review a backlog issue | traininghub-issue, then traininghub-invariants when several operations can break its rule |
| Write, update or review a pull request description | traininghub-verification, then traininghub-issue, which holds its format |
| Write, improve or evaluate a skill | skill-creator |

Most tasks match several rows: a new use case that stores a new value loads traininghub-domain,
traininghub-use-case, traininghub-persistence and traininghub-verification. Project skills win over
generic advice. Never edit a vendored skill, one with a `LICENSE.txt`. The
[plugin guide](.claude/references/plugins.md) covers plugin tools, `dotnet-test` and data boundaries.

## Read required documents in full

A document is read only when its whole text, from first line to last, was displayed to you and
reviewed. This covers every required guide, loaded skill and reference, and what they point to.

- **Not reading:** listing, counting, hashing or searching files, loading them into a script, reading
  extracts, headings, introductions, conclusions or summaries, or relying on an earlier session or
  prior knowledge.
- **Long files:** read consecutive chunks. Check the last complete line returned, resume at the next
  one, and fetch truncated output again until no line is missing.
- **No exception:** context pressure, time, size and token cost never justify skipping. If everything
  cannot fit, say so and name what remains unread. Never call an incomplete reading complete.
- **After a compaction or lost context:** load the task's skills again, then reread its instructions
  and references in full before continuing.
- **After guidance changes:** reread the changed documents and the references they affect in full,
  and share the updated report before resuming.
- **Subagents** follow this section and the skill steps on their own, for new, reassigned and resumed
  work alike. Name the skills and guides to load in full. Ask for the list before their first
  conclusion and the report before they start. Check it against every required file in their
  checkout, and settle gaps and conflicts first. Never ask for selective reading, scripted summaries
  or automated extraction.

Before implementing, send this report to the user, or to the lead if you are a subagent. Use one row
per required document, with its repository-relative path or, for an external skill, its source
identifier. The status is COMPLETE, PARTIAL or NOT READ. Write an unknown count as unknown.

| Path | Total lines | Reviewed lines (inclusive) | Status | Mandatory instructions | Gaps or conflicts |
|---|---:|---|---|---|---|
| Example.md | 120 | 1–40, 61–120 | PARTIAL | Verify both hosts | Lines 41–60 missing |

## Guides

- **Directory guides:** a `CLAUDE.md` loads when you read or edit a file in `src/Shared`, `src/DDD`,
  `src/DDDWithCqrs`, `src/Web`, `src/TrainingHub.Translations`, `src/TrainingHub.GeneratedClients`,
  `tests`, `tests/TrainingHub.Architecture.Tests` or `docs`. It names the skills for that area and
  imports the `AGENTS.md` beside it, which every tool shares. For a task that spans directories,
  read the guide of each one first.
- **Engineering reference:** [engineering.md](.claude/references/engineering.md) holds the detail on
  commands, CI traps, architecture, HTTP, localization, observability, C# style, documentation and Git.
- **Codex files:** do not read, follow or change the root `AGENTS.md`, `.agents/`, `.codex/`,
  `scripts/codex-workspace.md` or `scripts/check-codex.py` unless the user asks for a Codex change.
  They restate this file and the project skills for Codex.

## Before editing

1. Name the actor, the context, the business operation and what must remain true after it. Use the
   [glossary](docs/strategic-design/ubiquitous-language.md) to tell a training, a session and an
   occurrence apart, with the relevant sections of the README and `docs/strategic-design/`.
2. Follow [docs/adr/README.md](docs/adr/README.md) to the relevant decisions, amendments and
   replacements. Code that conflicts with an accepted decision is a defect unless a later decision
   changes the rule. A proposal only describes possible work.
3. Check `docs/functional/` for the rule ID, status and evidence. If rules conflict, give a concrete
   example, explain the choices and ask for the missing business decision.
4. Read the matching rules in `tests/TrainingHub.Architecture.Tests/Rules/` and the closest
   implementation in both stacks. Check the working tree for user changes and respect the scope.

**A bug the user reports gets its issue first.** The report is the request for that issue, even when
they only ask for the fix, so do not ask again. Search the backlog, establish the expected and the
observed behavior, and publish the Bug before editing any code. Then fix it in a pull request that says
`Closes #<number>`. If the rules already give the behavior they saw, tell them instead: it is no Bug.

## Context map

| Context | Aggregates | Domain services | Persists through |
|---|---|---|---|
| **Catalog** | `Trainer`, `Training` | `TrainingTransferDomainService` | `TrainingContext`, `IUnitOfWork` |
| **Scheduling** | `TrainingSession`, `TrainerCalendar`, `Enrollment`, `AttendanceSheet`, `FeedbackSurvey`, `FeedbackAnswer`, `RemovedAnswer`, `FeedbackRight`, `AuthorSearch`, `MakeUp`, `RoomClosure` | `TrainingSessionPlanningDomainService`, `EnrollmentDomainService` | `SchedulingDbContext`, `ISchedulingUnitOfWork` |

- A training describes an offer. A session owns its schedule, actual price and seats, and a
  `TrainingOccurrence` changes through its session.
- The shared Identity store holds accounts: `UserId` names an account, and Scheduling has its own
  `TrainerId`. `TrainingIdentityDbContext` shares the default schema and the outbox with Catalog.
  Scheduling has its own schema, unit of work and outbox.
- The shared domain lives in `src/Shared/<Context>`. The empty domain projects of each stack are
  deliberate.
- Never reference another context's model, query its tables or create a foreign key across schemas.
  Ask for facts through neutral application ports. An aggregate reaches a fact through its own domain
  port and makes the decision itself.

## Rules most often broken

The skills and directory guides give the detail and the reasons.

- **Invariants have one owner:** the value, then the entity, then the root. Entities change through
  their root, error codes stay with the aggregate, and a decision without an owner goes to a recorded
  domain service.
- **No primitives** in an aggregate, entity or domain service, factories included: the application
  builds the typed IDs and value objects and handles their refusals (ADR 0188).
- **Every public business method returns `Result` or `Result<T>`**, even when nothing can refuse it,
  and so does every `internal` mutation on a root (ADR 0130).
- **Return or handle every result,** never hide it in `Tap`, and save only on success. Name locals
  `result` or `...Result` (ADR 0131).
- **Read time once** in the application and pass `DateTimeOffset now` to the domain.
- **Domain events run inside the transaction** and their handlers never commit. Integration facts
  leave through the owning context's outbox and never carry a confidential note.
- **Classic DDD:** `Create`, `Enroll` and `Plan` return `Result<Guid>`, other writes `Result` (ADR 0129).
- **CQRS:** every command has a validator and answers a bare `Result`, which carries the ID for a 201.
  A query returns DTOs, never an aggregate or entity, even inside a DTO.
- **HTTP:** keep ownership checks, 404 concealment, version checks, 201 with Location and RFC 7807
  failures. After an API change, regenerate the clients and never edit them by hand.
- **Persistence:** map by shape, never with `OwnsOne`, `OwnsMany` or a constructor added for EF Core.
  Generate migrations for the owning context alone.
- **Screens:** ship every word in English, French and Russian, account text from `AccountResources`.
  A notification speaks its recipient's language (ADR 0158).

## Verify and deliver

```bash
dotnet build TrainingHub.slnx -c Release --no-incremental              # zero warnings
dotnet test TrainingHub.slnx -c Release --no-build --filter "FullyQualifiedName!~IntegrationTests"
dotnet test tests/TrainingHub.Architecture.Tests -c Release            # documentation changes too
```

- The integration suites need Docker. Report what passed, what failed, what could not run, and why.
- Test with AwesomeAssertions, bUnit for screens and the shared HTTP TestKit for both hosts.
- Give a new or changed business rule a stable functional ID and its test evidence. Keep the bounded
  contexts, event storming, glossary, context map and README graph in sync.
- A new architectural decision needs an ADR, its index row and an executable rule, seen failing on a
  compiling violation, or a documented exception. Never rewrite a merged ADR's body.
- Before any commit, push or pull request, read [engineering.md](.claude/references/engineering.md)
  in full, its [Git and GitHub section](.claude/references/engineering.md#git-and-github) included:
  - When committing for Maxime Poulain, use his Outlook Belgium address for both Git identities and
    never add his alternate address as a co-author.
  - Keep exactly one commit per pull request. Squash and rewrite its message on every update.
  - Keep session references out of commits and pull requests, even when a tool suggests them.
