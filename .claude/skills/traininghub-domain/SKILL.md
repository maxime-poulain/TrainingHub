---
name: traininghub-domain
description: Models and reviews the shared TrainingHub domain, meaning aggregates, entities, value objects, typed IDs, domain events, error codes, ports, specifications and recorded domain services, where every business method answers a Result. Use when adding or changing a business rule or a behavior of Trainer, Training, TrainingSession, TrainerCalendar, Enrollment or AttendanceSheet, a factory, a value object or an error code; when a primitive such as a string, Guid, int or decimal carries business meaning; when a rule depends on the present instant; or when reviewing any change under src/Shared/*/*.Domain. Both the classic DDD and the CQRS stacks call this one domain.
---

# TrainingHub domain

Both hosts call the same aggregates in `src/Shared/Catalog/TrainingHub.Shared.Catalog.Domain` and
`src/Shared/Scheduling/TrainingHub.Shared.Scheduling.Domain`, built on the kernel in
`src/Shared/TrainingHub.Shared`. A rule written there is written once. Nearly every modeling question
is already decided by an ADR and held by an architecture rule, so find the decision and copy the
nearest neighbor instead of choosing again.

## Identify the business rule

Read the owning context’s chapter 05 or its current functional register before
modeling a change. For a new permanent rule use `XXX-BR-NNNN` in chapter 05.
Take the first three letters of the full English context name in uppercase and
four digits starting at `0001`, for example `CAT-BR-0001` or `IDE-BR-0001`.
Follow the [prefix and collision procedure](../../../docs/conventions/artifact-identification.md#permanent-business-rule-ids).
Resolve a shared prefix with the product owner before allocation. Keep legacy
IDs during migrations and use local `BR-01` references in issues.

## Rules that hold for every change

1. **Every public or internal mutation of an aggregate root answers `Result` or `Task<Result>`**, even
   when nothing can refuse it today. It then ends on `return Result.Success();`, as
   `Trainer.MarkForDeletion` does. A value-producing operation answers `Result<T>` with the value or
   the errors. Only `private` and `protected` helpers, such as `AddDomainEvent`, may return `void`
   (ADR 0130, `NoBehaviorOfAnAggregate_AnswersNothing`).
2. **A business refusal is a failed `Result`, never an exception.** An exception signals a programming
   error, such as a null argument caught by `ArgumentNullException.ThrowIfNull`.
3. **Nothing changes before the last check passes**, and a domain event is raised only for what
   actually changed. A refused behavior leaves state and pending events exactly as they were.
4. **The domain never reads a clock.** A rule that depends on time takes `DateTimeOffset now`
   (ADR 0113, `NoDomainType_ReadsAClock`).
5. **No primitive where a business value exists.** Identity is a typed ID. A value with rules,
   equality or behavior is a sealed `ValueObject` with one private constructor and a factory
   answering `Result<T>`. The application layer calls that factory and handles its refusal: an
   aggregate, an entity or a domain service receives the value, never the primitive (ADR 0188,
   `NoDomainOperation_TakesAPrimitive`).
6. **Every refusal uses a code from its aggregate's `*ErrorCodes` holder**, valued
   `{Aggregate}.{WhatWasRefused}`, with a message that is a full sentence.
7. **Every caller uses the answer.** `Bind` continues on success, `Match` or `MatchAsync` produces an
   answer, `Switch` runs effects, and a save happens only on success. A local that holds a result is
   named `result` or ends in `Result` (ADR 0131).

## Deliberate departures from general DDD advice

These look like mistakes to a general checklist and are not. Do not "fix" them. Changing one takes a
new ADR that amends the old one (see the `traininghub-adr` skill).

- **No domain service by default.** A fact the aggregate lacks comes to it through a port declared
  beside it, and the aggregate decides (ADR 0030). A domain service exists only by record (ADR 0036).
- **One use case may change a session and its trainer's calendar together**, through
  `TrainingSessionPlanningDomainService` (ADR 0117). "One aggregate per transaction" is not the rule.
- **A specification names a business rule.** It is not a query language (ADR 0028).
- **Classes are sealed** unless inheritance is a recorded decision (ADR 0014).
- **A value object is a class**, never a `record` or a `struct`, and a closed set is a `ValueObject`
  with static instances, never an `enum`.

## Workflow

Copy this checklist and tick it as you go:

```
Domain change:
- [ ] 1. Owner found: the aggregate and its context are named
- [ ] 2. Inputs typed: value objects and typed IDs, no business primitive
- [ ] 3. Behavior written: guard, check every rule, change, raise, answer
- [ ] 4. Missing facts brought in through a port or a recorded domain service
- [ ] 5. Every caller in both stacks handles the answer
- [ ] 6. Facts written in the domain test project
- [ ] 7. Verification loop green
```

1. **Find the owner.** Resolve the [current rule](../../../docs/conventions/README.md).
   Read chapters 02, 07 and 08 where available for vocabulary, model and invariants.
   Check the shared glossary for existing terms. Place the rule on the aggregate of its own context,
   using the context map in `CLAUDE.md`. Name what another context owns by value, with this context's
   own identifier, and ask for it through a port. Open the closest existing behavior and copy its shape.
2. **Type the inputs.** Swap two parameters of the same primitive type in your head. If the swap
   changes the rule, each one needs its own value object. Convert boundary data in the application
   layer, never in the aggregate. Apply `references/values-and-identifiers.md`.
3. **Write the behavior** in this order: guard the arguments, check every rule, change the state, raise
   `{Aggregate}{WhatHappened}DomainEvent`, then answer. Keep the failure contract of the neighbor:
   collect independent refusals in an `ErrorCollection` where the operation reports them all, and
   stop at the first refusal for sequential transitions. Respect recorded access boundaries, such as
   `internal` behaviors that only a domain service reaches. Apply `references/aggregates.md`.
4. **Bring what the aggregate lacks.** A fact arrives through a port beside the aggregate and the
   behavior becomes `async`. A decision with no single owner goes through a recorded domain service.
   Apply `references/beyond-one-aggregate.md`.
5. **Trace every caller** in `src/DDD`, `src/DDDWithCqrs`, domain event handlers and the development
   seed. Each one must use the answer and save only on success. For the application side, apply the
   `traininghub-use-case` skill.
6. **Prove it** in `tests/Catalog/TrainingHub.Shared.Catalog.Domain.Tests` or
   `tests/Scheduling/TrainingHub.Shared.Scheduling.Domain.Tests`, with the builders under `Helpers/`.
   Cover the success with its new state and event, and each real refusal with its code, unchanged state
   and no new event. Test time limits just before, at and just after the boundary by handing instants.
   Never invent a refusal to reach coverage. Name each fact `Behavior_Situation_Outcome`.

## Verification loop

```bash
dotnet build TrainingHub.slnx -c Release --no-incremental
dotnet test tests/Catalog/TrainingHub.Shared.Catalog.Domain.Tests -c Release --no-build
dotnet test tests/Scheduling/TrainingHub.Shared.Scheduling.Domain.Tests -c Release --no-build
dotnet test tests/TrainingHub.Architecture.Tests -c Release --no-build
```

Run the domain test project of the context you changed. When something fails, fix it and rerun only
what failed until everything passes. The architecture suite catches public setters, public
constructors, unsealed classes, clock reads, codes built at the call site and behaviors that answer
`void`.

## Done when

- [ ] Every public or internal root mutation answers `Result` or `Task<Result>`, checked separately
      from its private helpers.
- [ ] No public constructor, public setter, mutable collection handed out or reference to another
      aggregate, and every new class is sealed.
- [ ] Every value object has one private constructor and a factory answering `Result<T>`.
- [ ] Every refusal carries a code of its aggregate's holder and a full-sentence message.
- [ ] No clock is read in a domain project.
- [ ] No new `*DomainService` exists without its ADR and its entry in `RecordedDomainServices`.
- [ ] Every caller handles the answer, in both stacks.
- [ ] Domain tests cover the success and each refusal, with AwesomeAssertions and
      `ResultAssertionExtensions`.
- [ ] XML documentation on every public member, a clean Release build with zero warnings and a green
      architecture suite.
- [ ] If a decision changed: a new ADR, its index row and its rule, through `traininghub-adr`.

## References

Read a file in full before the work its row names, for a question or a review as much as for a
change.

| File | Applies to |
|---|---|
| `references/aggregates.md` | A behavior, a factory, a domain event, an entity inside an aggregate or the handling of a `Result` |
| `references/values-and-identifiers.md` | A value object, a value of a closed set, a typed ID or an error code |
| `references/beyond-one-aggregate.md` | A rule that needs a fact the aggregate lacks, a second aggregate, a specification or another context |

For a review, apply the same rules and the "Done when" list to the diff without editing. Report each
finding with its file and line, the rule it breaks and the smallest example that shows it.
