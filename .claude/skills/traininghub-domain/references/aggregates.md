# Aggregates and their behaviors

How an aggregate is shaped, what its behaviors answer, and how a caller uses the answer. The
neighbor named on each line holds the real code, and it wins if this page ever disagrees with it.

## Contents

1. The shape of an aggregate
2. Factories
3. Every behavior answers a Result
4. The behaviors that predate the rule
5. Writing a behavior
6. Facts raised
7. No data out
8. An entity inside an aggregate
9. Using the answer
10. Tests

## 1. The shape of an aggregate

`Training` and `TrainingSession` are the models.

- `public sealed class Training : AggregateRoot<TrainingId>` (`EveryAggregate_IsSealed`).
- One private constructor taking the identifier and what can never be absent
  (`NoAggregate_HasAPublicConstructor`).
- Properties with `private set` (`NoDomainType_HasAPublicSetter`).
- A collection is a private `List<T>` exposed as a read-only view:
  `public IReadOnlyCollection<Topic> Topics => _topics.AsReadOnly();`
  (`NoDomainType_HandsOutAMutableCollection`).
- Another aggregate is held by its identifier, never by reference
  (`NoAggregate_HoldsAnotherAggregate`).
- A limit the business names is a public constant on the aggregate, such as
  `Training.MaximumPerTrainer`, so a message and a test read the same number.

## 2. Factories

A static factory is the only way an aggregate comes to exist. What it answers follows whether it
can refuse:

- **It can refuse, or it asks a port: `Result<T>` or `Task<Result<T>>`.** `Training.CreateAsync`
  asks four ports and answers `Task<Result<Training>>`.
- **It cannot refuse: the aggregate itself.** `Trainer.Create`, `TrainingSession.CreateDraft` and
  `TrainerCalendar.OpenFor` take parts that are already valid and carry no rule across them.

The factory takes value objects, one parameter each, not a parameter object of primitives: the
shape of what the application layer receives is none of the domain's business. It raises the
`*CreatedDomainEvent` where one exists.

The rule of section 3 is about changing an aggregate that exists. It does not change what a factory
answers.

## 3. Every behavior answers a Result

**A method that changes an aggregate answers `Result`, or `Task<Result>` when it asks a port. This
holds for public and internal behaviors alike, and for one that nothing can refuse today: it
answers `Result.Success()`.**

```csharp
public Result Withhold(WithholdingReason reason)
{
    ArgumentNullException.ThrowIfNull(reason);

    if (Status == TrainingStatus.Withheld)
    {
        return Result.Failure(TrainingErrorCodes.AlreadyWithheld,
            "This training is already withheld.");
    }

    Status = TrainingStatus.Withheld;
    WithholdingReason = reason;
    AddDomainEvent(new TrainingWithheldDomainEvent(Id, TrainerId, Title, reason));

    return Result.Success();
}
```

What follows from it:

- Never `void`, never the aggregate, never `Result<T>`, never a value.
- A behavior with no rule yet is written the same way and ends on `return Result.Success();`. Its
  remark says that nothing refuses it today.
- A rule that arrives later changes the body, not the signature, and no caller has to learn that
  the behavior can now fail.
- Inside the domain, a second change that answers a `Result` is chained with `Bind`. `Tap` takes an
  action and would drop that answer. Once the calendar's behaviors are converted (section 4), the
  planning service reads:

```csharp
return trainingSession.Discard()
    .Bind(() => trainerCalendar.ReleaseSession(trainingSession.Id));
```

> **Not yet recorded.** This rule was decided after the code below was written. Until its record
> exists, `NoAggregate_ReturnsData` still accepts `void`, and the README's domain model section
> still describes `Trainer.Edit` as returning nothing on purpose. The record that makes the rule
> amends that section and adds the architecture rule. Delete this note when it lands.

## 4. The behaviors that predate the rule

Eight behaviors still answer `void`:

| Aggregate | Behavior |
|---|---|
| `Trainer` | `Edit`, `AttachPhoto`, `RemovePhoto`, `MarkForDeletion` |
| `Training` | `MarkForDeletion`, `TransferTo` |
| `TrainerCalendar` | `Release`, `ReleaseSession` |

- **They are debt, not precedent.** A new behavior never copies them, however close the neighbor.
- **Converting them is a change of its own.** It touches their callers in both stacks, the domain
  services that call them (`TrainingSessionPlanningDomainService` chains on the calendar's with
  `Tap`), their tests, and the README section. Do not convert one in passing while doing something
  else; say that it is still to do.
- When a task changes the body of one of them anyway, convert that one in the same change, with
  its callers and its tests.

## 5. Writing a behavior

In this order:

1. **Guard the arguments.** `ArgumentNullException.ThrowIfNull` on each reference: a null here is a
   bug in the caller, not a refusal of the business.
2. **Check every rule and answer the first refusal**, with a code from the aggregate's own holder
   and a sentence: `Result.Failure(TrainingSessionErrorCodes.PriceFrozen, "Somebody has enrolled:
   the price can no longer change.")`. A refusal several behaviors share is a private method, as
   `CanceledSession()` is.
3. **Only then change the state.** Nothing is assigned before the last check has passed, so a
   refused behavior leaves the aggregate exactly as it was.
4. **Raise the fact**, if the change is one somebody reacts to.
5. **`return Result.Success();`**

Around it:

- **Parameters are value objects and typed identifiers**, already valid when they arrive.
- **A rule that depends on what time it is takes `DateTimeOffset now`**, as
  `TrainingSession.Unpublish(now)` does. The application layer reads the clock once per use case,
  so every aggregate it touches is judged at the same instant. No `DateTimeOffset.UtcNow`, no
  `DateTime.UtcNow` and no `TimeProvider` in a domain project (ADR 0113,
  `NoDomainType_ReadsAClock`).
- **A rule that needs a fact the aggregate lacks takes the port that answers it**, and the behavior
  becomes `async` and answers `Task<Result>`, as `Training.PublishAsync` does.
- **A door that must close is closed in every behavior that reaches it.** `Training.Unpublish`
  refuses a withheld training for the same reason `PublishAsync` does: otherwise the interdiction
  is lifted in two moves.
- **A behavior only a domain service may call is `internal`.** `Training.TransferTo` and
  `TrainingSession.Cancel` cannot be called from outside the domain assembly, so skipping the
  service does not compile.

## 6. Facts raised

- A domain event is a `sealed record` implementing `IDomainEvent`, named
  `{Aggregate}{WhatHappened}DomainEvent`, in the aggregate's `DomainEvents/` folder, carrying typed
  identifiers and value objects.
- Raise it with `AddDomainEvent`, only when something actually changed. `Trainer.Edit` compares
  with the value objects' equality and raises a fact per attribute that moved.
- When the event needs the former state, build it before assigning: `Training.TransferTo` raises
  the transfer with both owners, then reassigns.
- A reaction runs inside the save and commits with it. The aggregate raises; it never dispatches.

## 7. No data out

An aggregate answers whether a change was allowed. It is not a way of reading state
(`NoAggregate_ReturnsData`).

- A behavior never hands back what it displaced or produced. A caller that needs the former value
  reads the property before the call, as the photo use cases do (ADR 0021).
- The one exception is a boolean question that wears a domain specification, pinned by name in the
  rule's `SpecificationQuestions`: `Training.IsOwnedBy` (ADR 0028). A new question is a new decision
  and arrives there with its record.
- A value object may answer questions about itself, such as `EnrollmentPeriod.HasClosedAt(instant)`.
  The rule is about aggregates.

## 8. An entity inside an aggregate

`TrainingOccurrence` is the model: sealed, an `internal static` factory (`Plan`), `internal`
methods, reached and changed only through its root. The refusals are the root's: it is
`TrainingSession.ScheduleOccurrence` that answers the `Result`.

## 9. Using the answer

- `Result` exposes no `IsSuccess` and no `Value`. A caller uses `Match`, `MatchAsync`, `Bind` or
  `Switch`, so the failure branch is always written.
- A use case stages and saves only on success, and passes the failure on untouched.
  `UnpublishTrainingCommand` is the model:

```csharp
var result = training.Unpublish();

return await result.MatchAsync(
    onSuccess: async () =>
    {
        trainingRepository.Update(training);
        await unitOfWork.SaveChangesAsync(cancellationToken);
        return Result.Success();
    },
    onFailure: Result.FailureAsync);
```

- Never call a behavior and drop its answer, in either stack, a domain event handler included.
- Several parts that can each fail are collected with an `ErrorCollection`, so the caller gets
  every refusal at once rather than the first.

## 10. Tests

- Where: `tests/Catalog/TrainingHub.Shared.Catalog.Domain.Tests` and
  `tests/Scheduling/TrainingHub.Shared.Scheduling.Domain.Tests`, under the same folders as the
  domain.
- Build the starting state with what `Helpers/` already offers: `TrainingBuilder` and
  `TrainerBuilder` in the Catalog; `Sessions`, `PlannedSession`, `Deliveries`, `Prices` and
  `Moments` in Scheduling.
- Assert the answer with `ShouldBeSuccess()`, `ShouldBeFailure()` and `ShouldContainError(code)`
  from `ResultAssertionExtensions`, and the state with AwesomeAssertions. `Assert.*` is refused by
  a rule (ADR 0007).
- For each refusal: the code, and that the state and the raised facts did not move. For the
  success: the new state and the fact raised.
- A fact is named `Behavior_Situation_Outcome`, as `Withhold_ATrainingAlreadyWithheld_IsRefused`
  is, and carries its XML summary.
- A rule about time is tested by handing instants, never by waiting or reading the clock.
