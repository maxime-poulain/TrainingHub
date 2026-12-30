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

## Load the skills of the task

The kind of task decides which skills load, and when. Do this for every new task, a question or an
analysis included, without waiting for the user to name a skill. Load nothing before the task is
known, and nothing only because it might help.

1. Find the task in the table and take the rows it touches, not your own estimate of need.
2. Load a row's skills with the Skill tool, in the order given, when the work reaches the part they
   cover and before you analyze, design, review or edit that part. A part the task never reaches
   loads nothing.
3. The Skill tool displays the whole `SKILL.md`, so do not read that file again. Read a reference of
   the skill in full when the task does what the skill says that file applies to, and leave the
   others unread.
4. Before your first conclusion or edit on that part, send the report of the next section.

| Kind | Task | Skills, in order |
|---|---|---|
| Ask | Answer a question or analyze, changing nothing | Those of the rows whose work it asks about, and none to report what a rule, a record or the code says |
| Specify | Write, rewrite, split or review a backlog issue | traininghub-issue, then traininghub-invariants when several operations can break its rule |
| Build | Model or review a business concept, a value object, an event or a `Result` behavior | traininghub-domain |
| Build | Add or review a use case, an endpoint, a command or a query in both stacks | traininghub-use-case, then traininghub-domain for a new rule |
| Build | Check a rule across transitions, concurrent requests, workers or retries | traininghub-invariants |
| Build | Map, migrate or query data | traininghub-persistence |
| Build | Investigate query performance | traininghub-persistence, then optimizing-ef-core-queries |
| Build | Build or change a screen, a dialog or its translations | traininghub-ui, then frontend-design when the visual design changes |
| Build | Record or revise an architectural decision | traininghub-adr, then traininghub-architecture-rule |
| Build | Write, change or diagnose an architecture rule or a guarded sentence | traininghub-architecture-rule |
| Build | Refactor C# without changing behavior | csharp-refactoring |
| Build | Fix a bug the user reports | traininghub-issue, then traininghub-verification, whose regression test fails before the fix, then the rows of the code it touches |
| Build | Write, improve or evaluate a skill | skill-creator |
| Verify | Choose and run the evidence before delivery or a pull request | traininghub-verification |
| Verify | Write, review or prove a test catches a change | traininghub-verification, then dotnet-test's test-authoring, test-review or test-evidence |
| Deliver | Write, update or review a pull request description | traininghub-issue, which holds its format and condenses the evidence already gathered |
| Review | Review a pull request | pr-review-toolkit:review-pr, then the project skills of the code it touches |

A task often crosses several rows, one after another: a new use case that stores a new value loads
traininghub-use-case first, traininghub-domain when it writes the rule, traininghub-persistence when
it maps the value and traininghub-verification when it gathers the evidence. Project skills win over
generic advice, and a project skill replaces a plugin or account skill of the same name. Never edit
a vendored skill, one with a `LICENSE.txt`. The [plugin guide](.claude/references/plugins.md) covers
plugin tools, `dotnet-test` and data boundaries.

## Read what the task requires, whole

Guidance is required reading: a loaded `SKILL.md`, a reference that applies, a guide, or the section
of one that this file or a skill names. It is read only when that whole text, from first line to
last, was displayed to you and reviewed. The glossary, the records, the functional rules and the
code are sources instead: search them and read the parts the task concerns.

- **Not reading:** listing, counting, hashing or searching files, loading them into a script, reading
  extracts, headings, introductions, conclusions or summaries, or relying on an earlier session or
  prior knowledge.
- **Long files:** read consecutive chunks. Check the last complete line returned, resume at the next
  one, and fetch truncated output again until no line is missing.
- **Cost never shortens a required document.** The task decides what is required. Context pressure,
  time, size and token cost do not. If everything cannot fit, say so and name what remains unread.
  Never call an incomplete reading complete.
- **After a compaction or lost context:** load again the skills that the remaining work needs, and
  reread their references that still apply.
- **After guidance changes:** reread the changed documents that your task requires, and share the
  updated report before resuming.
- **Subagents** follow these two sections on their own, for new, reassigned and resumed work alike.
  Each one pays for its own reading, so give it its kind of task and the rows it covers, and nothing
  wider. Ask for its report before its first conclusion, and settle gaps and conflicts first. Never
  ask for scripted summaries or automated extraction in place of reading.

The report goes to the user, or to the lead if you are a subagent. It has one row per document read
and one per reference of a loaded skill left unread, each named by its repository-relative path or,
for an external skill, its source identifier. The status is COMPLETE, PARTIAL or NOT READ.

| Document | Status | Gaps, conflicts or why unread |
|---|---|---|
| .claude/skills/traininghub-domain/SKILL.md | COMPLETE | |
| .claude/skills/traininghub-domain/references/beyond-one-aggregate.md | NOT READ | The rule needs no fact from outside its aggregate |

## Guides

- **Directory guides:** a `CLAUDE.md` loads when you read or edit a file in `src/Shared`, `src/DDD`,
  `src/DDDWithCqrs`, `src/Web`, `src/TrainingHub.Translations`, `src/TrainingHub.GeneratedClients`,
  `tests`, `tests/TrainingHub.Architecture.Tests` or `docs`. It names the skills for work in that
  area, which load as the table says: opening a file there loads none by itself. It imports the
  `AGENTS.md` beside it, which every tool shares. For a task that spans directories, read the guide
  of each one first.
- **Engineering reference:** [engineering.md](.claude/references/engineering.md) holds the detail on
  commands, CI traps, architecture, HTTP, localization, observability, C# style, documentation and
  Git, one section per subject. Read the sections that this file or a skill names and the one of a
  subject you change, each whole.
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
3. Follow the [documentation conventions](docs/conventions/README.md) to find the authoritative
   rule in chapter 05 or the current functional page. Check its ID, status and evidence and
   the local vocabulary when available. If rules conflict, give a concrete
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
- Before any commit, push or pull request, read the
  [Git and GitHub section](.claude/references/engineering.md#git-and-github) of the engineering
  reference:
  - When committing for Maxime Poulain, use his Outlook Belgium address for both Git identities and
    never add his alternate address as a co-author.
  - Keep exactly one commit per pull request. Squash and rewrite its message on every update.
  - Keep session references out of commits and pull requests, even when a tool suggests them.
