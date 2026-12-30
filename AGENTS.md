# TrainingHub for Codex

TrainingHub teaches Domain-Driven Design through two implementations of the same use cases.
One domain model serves both. Keep the two application styles visible to a reader.

| | Classic DDD | DDD with CQRS |
|---|---|---|
| Entry point | [src/DDD](src/DDD/AGENTS.md) | [src/DDDWithCqrs](src/DDDWithCqrs/AGENTS.md) |
| Write | Application Service method | Command and handler |
| Read | Service retrieval method over a named repository operation | Every query projects a DTO, list or page of DTOs. Never expose an aggregate, even inside a DTO. |
| Creation | The service returns `Result<Guid>` | The command carries its ID and returns `Result` |

## Mandatory Agent Initialization Protocol

### 1. Scope

Every lead agent and subagent must complete this protocol each time it starts, resumes,
or receives a new assignment, regardless of role, specialization, or task size. Complete
it before analyzing requirements, designing a solution, reviewing code, or making changes.
Read both root guides. Follow the Codex file list below even where Claude has a different scope.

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

## Essential conventions

Apply these rules to design proposals and code examples as well as implementation and tests.
After initialization, [choose a workflow](#choose-a-workflow) for the task. Before proposing
code, check the relevant ADRs and a neighboring implementation.

### Model the business rule

- Check for primitive obsession. Keep transport primitives at the boundary.
  Use strongly typed identifiers in the domain. For example, pass `TrainingSessionId` when
  referring to a session from another aggregate.
- Model a business value with its own rules, equality or behavior as an immutable
  `sealed class` deriving from `ValueObject`. Never use a `record` or `struct` for a domain
  value object. Give it one private constructor, a factory returning `Result<T>` and
  `GetEqualityComponents()`. Follow [values and identifiers](.claude/skills/traininghub-domain/references/values-and-identifiers.md).
- Let the aggregate guard rules across values. Raise a domain event only for a business
  fact that occurred. Test refusals for unchanged state and no new events.

### Choose the business result before writing the method

Apply Railway Oriented Programming to **every public business method**. The deciding
question is whether success carries a value, even if failure is impossible today.

- If you would write `void`, return `Result`. If no rule can refuse the action today,
  finish with `return Result.Success();`. See `Trainer.MarkForDeletion` (ADR 0130).
- If the operation produces a value, return `Result<T>`. Success carries the value and
  failure carries the collection of errors. Async equivalents are `Task<Result>` and
  `Task<Result<T>>`. Keep the creation contracts in the table above.
- Name every local variable holding `Result` or `Result<T>` either `result` or a noun
  followed by `Result`, such as `markResult` or `reasonResult`. This includes `var` and
  awaited results in both `src/` and `tests/` ([ADR 0131](docs/adr/0131-say-result-in-the-name-of-a-variable-that-holds-one.md)).
- Run independent validations and collect all refusals in `ErrorCollection` before changing
  state. For example, report both an invalid attendance mark and a missing reason in one
  response. Use `Bind` only when the next operation depends on the previous success.
- Return the result to the caller or handle it.
  Use `Match` or `MatchAsync` to produce an answer and `Switch` to handle both branches
  for effects. Save only on success. Never discard a result or use `Tap` to hide one.

`private` and `protected` helpers may return `void`. For example, public
`Trainer.MarkForDeletion()` returns `Result` even though it only calls the protected
`void AddDomainEvent(...)` helper. ADR 0130 also requires `Result` for `internal` mutations
on aggregate roots. Keep that specific guard scoped to roots.

When an existing signature differs, identify the contract and trace callers in both stacks
before changing it. Technical callback and test signatures do not define business conventions.

### Document business changes in the same pull request

For every new or changed business rule, update the functional rules and their test evidence.
Follow the [documentation guide](docs/AGENTS.md) to update the affected bounded contexts,
event storming and [ubiquitous language](docs/strategic-design/ubiquitous-language.md),
even when the change adds no domain type.

## Scope the task

Run solution commands from the repository root. Read each affected guide. Codex loads
instructions along the path to its working directory, so a root session can miss a guide
under `src/` or `tests/`. Use the links below when crossing directories.

For a review, lead with concrete findings, their source locations and the smallest failing
example. Separate reproduced behavior from untested risks. For an implementation, reproduce
the defect first when possible and check both stacks for callers of the shared code.

## Start with the business question

1. Read the relevant [README](README.md) sections, [strategic design](docs/strategic-design/README.md)
   and [functional rules](docs/functional/README.md). Name the actor, context and invariant.
   Catalog owns the offer. Scheduling owns the dated session, its actual price and seats.
   Use the [business glossary](docs/strategic-design/ubiquitous-language.md) to distinguish terms such as
   training, session and occurrence before reading the code.
2. Follow the [ADR index](docs/adr/README.md) through amendments and replacements. Check the
   corresponding architecture tests and the closest use case in each stack. Distinguish proposed
   work from implemented rules. If two rules conflict, give a concrete example and clarify the
   business choice before implementing it.
3. Read the local guides below for the files you touch, including when starting at the root.
   Use the [engineering reference](.claude/references/engineering.md) for detailed conventions.
   Explain any new architectural choice and its trade-offs before implementing it.

## Choose a workflow

- [Documentation conventions](docs/conventions/README.md) apply to both stacks. Resolve
  the owning context and the active rule before editing. Follow the issue-to-PR trace.
- [Issues and pull requests](.agents/skills/traininghub-issue/SKILL.md) — use `$traininghub-issue`.
- [Architecture tests](.agents/skills/traininghub-architecture-rule/SKILL.md) — use
  `$traininghub-architecture-rule` for executable decisions and guarded documentation.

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

When discovery is unavailable, open `.agents/skills/<name>/SKILL.md` and follow its link
to the [shared instructions](.claude/skills/). Resolve references from the shared file.
Keep project guidance ahead of generic advice. Preserve vendored skills and their licenses.

## Maintain a shared skill

For a project skill, edit the procedure in `.claude/skills/<name>/SKILL.md`. Its
`.agents/skills/<name>/SKILL.md` entry gives Codex the name, description and a relative
link to that procedure. Follow the [domain entry](.agents/skills/traininghub-domain/SKILL.md)
when adding a skill. Put optional Codex presentation settings in `agents/openai.yaml`
beside the entry. Keep examples and evaluation cases with the shared procedure. Put a
rule that applies to all work in a directory in its nearest common `AGENTS.md`.

## Parallel work

Use [project roles](.codex/agents/) when the user requests delegation. Choose
`ddd-reviewer` for aggregate design, `business-rules-reviewer` for transitions and
concurrency, `architecture-reviewer` for ADRs and parity, `persistence-reviewer`
for EF Core, `test-reviewer` for coverage and `frontend-developer` for UI changes.
Give each agent its checkout and scope. Reviews are read-only. If named roles are
unavailable, pass the matching profile's instructions to the requested agent.

When asked to split a change, assign separate worktrees to independent edits. Agree on shared
contracts, ADR numbers and functional IDs before editing. Review the combined diff and exercise
interactions between changes before claiming compatibility.

## Delivery

Converse with the user in French by default, including progress updates, questions,
reviews and examples. Keep the English terms from the [Ubiquitous Language](docs/strategic-design/ubiquitous-language.md)
in French sentences. For example, “Le Trainer peut refuser un Enrollment avant la première
Occurrence de la Session.” Use the glossary's business terms in prose and exact identifiers
when discussing code. Follow an explicit request to switch languages.

Use American English for code, documentation, tests, Git and
GitHub. Keep localized content in its target language. Report the tests that actually ran,
unverified cases and any unresolved decision.

When committing for Maxime Poulain, use his Outlook Belgium address for both Git identities.
Never add his alternate address as a co-author. Follow the [commit checks](.claude/references/engineering.md#commits).

Keep every Codex pull request at exactly one commit. Before opening it and on every update,
squash any additional commits and rewrite the subject and body to describe the entire change.
Follow the [pull request workflow](.claude/references/engineering.md#pull-requests), including
the explicit lease on updates and the final commit count check on GitHub.
