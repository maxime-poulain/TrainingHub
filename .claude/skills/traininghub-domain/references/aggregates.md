# Aggregates and their behaviors

How an aggregate is shaped, what its behaviors answer, and how a caller uses the answer. The
neighbor named on each line holds the real code, and it wins if this page ever disagrees with it.

## Contents

1. The shape of an aggregate
2. Factories
3. Every behavior answers a Result
4. A behavior nothing refuses today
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

The application layer turns primitives into value objects, gathers their errors, and calls the
factory only when every value is valid, as `TrainerProfileFactory` does for a trainer. The factory
never checks again what a value object already guarantees.

What the factory answers follows from the rules it owns (ADR 0130):

- **No rule of its own: the object itself.** `Trainer.Create`, `TrainingSession.CreateDraft` and
  `TrainerCalendar.OpenFor` have nothing to refuse once their arguments are valid.
- **A rule that valid arguments can still break: `Result<T>` or `Task<Result<T>>`.**
  `Training.CreateAsync` refuses a suspended trainer or a full catalog, and `AttendanceSheet.Open`
  refuses an occurrence that has not started.

A value object's own factory receives the primitives, so it answers `Result<T>` when it can refuse
them.

The factory takes value objects, one parameter each, not a parameter object of primitives: the
shape of what the application layer receives is none of the domain's business. It may also be handed
other aggregates the use case loaded, to read and never hold: `AttendanceSheet.Open` and
`OpenToPresume` read the session and its enrollments to copy the day's schedule and roster, and keep
only their identifiers. It raises the
`*CreatedDomainEvent` where one exists.

The rule of section 3 is about changing an aggregate that exists. It does not change what a factory
answers.

## 3. Every behavior answers a Result

**A public or internal method that changes an aggregate root answers `Result`, or `Task<Result>` when it asks a port. This
holds for public and internal behaviors alike, and for one that nothing can refuse today: it
answers `Result.Success()`.** ADR 0130 records it, and `NoBehaviorOfAnAggregate_AnswersNothing`
fails on a public or internal instance method of an aggregate that answers `void` or a bare
`Task`.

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

- A public or internal root mutation has no success payload. Use `Result` or `Task<Result>`.
- `private` and `protected` helpers may return `void`. For example, the protected
  `AggregateRoot.AddDomainEvent` records a pending event. The public operation that calls it
  still returns `Result`. If a helper does return a result, its caller must handle it.
- A behavior with no rule yet is written the same way and ends on `return Result.Success();`. Its
  remark says that nothing refuses it today.
- A rule that arrives later changes the body, not the signature, and no caller has to learn that
  the behavior can now fail.
- Inside the domain, a second change that answers a `Result` is chained with `Bind`. `Tap` takes an
  action and would drop that answer. The planning service reads:

```csharp
return trainingSession.Discard()
    .Bind(() => trainerCalendar.ReleaseSession(trainingSession.Id));
```

- `NoBehaviorOfAnAggregate_AnswersNothing` guards the return type. The separate
  `NoAggregate_ReturnsData` rule guards the absence of a payload on a root mutation.
  Apply both checks even when the only effect is recording an event.

## 4. A behavior nothing refuses today

The event-only example is `Trainer.MarkForDeletion`. Recording the event changes what
will be dispatched. There is no payload and no refusal today.

```csharp
public Result MarkForDeletion()
{
    AddDomainEvent(new TrainerDeletedDomainEvent(Id, Photo?.PhotoId));

    return Result.Success();
}
```

As a caller, handle the result even today. A future refusal must stop the next operation.
For example, a successful deletion request can be chained with another result-returning
operation using `Bind`. Section 9 shows where to save.

ADR 0130 converted eight behaviors. Use `Trainer.AttachPhoto` as a model for an infallible
change. `Training.MarkForDeletion` gained refusals in ADR 0151. The erasure path now calls
`Training.EraseWithItsTrainer`.

| Aggregate | Behaviors at ADR 0130 |
|---|---|
| `Trainer` | `Edit`, `AttachPhoto`, `RemovePhoto`, `MarkForDeletion` |
| `Training` | `MarkForDeletion`, `TransferTo` |
| `TrainerCalendar` | `Release`, `ReleaseSession` |

`TrainingSession.Complete`, written later, is the same shape for a different reason: it is a
question the settlement asks every pass, and a session that is not published, or whose days do not
all have an outcome yet, is left as it is and answers `Result.Success()`.

- **The body changes, then answers `Result.Success()`.** Its `<returns>` and its remarks say that
  nothing refuses it today, so a reader is told what the signature no longer says.
- **Its callers are written as if it could refuse**, because one day it may: match, save on
  success, pass the failure on. That branch cannot run until a rule exists, so no test reaches it;
  that is the price ADR 0130 accepted.
- **A caller that answers no `Result` turns a refusal into an exception** rather than going on.
  `DeleteTrainingWhenTrainerDeletedDomainEventHandler` throws inside the save that dispatched it,
  which takes the trainer's erasure back with it, and the development seed throws through its
  `Applied` helper, as its `Value` helper does for a factory.
- **A session's behavior that frees the trainer takes a `Func<Result>`**, not an `Action`, and binds
  it: `LoseItsTraining`, `LoseItsTrainer` and `SettleEnrollment` each take `freeTheTrainer` that
  way.

## 5. Writing a behavior

In this order:

1. **Guard the arguments.** `ArgumentNullException.ThrowIfNull` on each reference: a null here is a
   bug in the caller, not a refusal of the business.
2. **Preserve the operation's failure contract.** Publication collects independent errors in
   `TrainingSession.PublishAsync`. Sequential transitions stop on the first refusal. Use a code
   from the aggregate's own holder, such as `TrainingSessionErrorCodes.PriceFrozen`, and a
   message that forms a complete sentence. Reuse shared refusals through a private method
   such as `FinalSession()`.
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
- **Follow the recorded access boundary.** `Training.TransferTo` and `TrainingSession.Cancel`
  are internal. The public seat operations on `TrainingSession` are reserved for
  `EnrollmentDomainService` by `EnrollmentRules` (ADRs 0127 and 0142). Use the service even
  where a direct call would compile.

## 6. Facts raised

- A domain event is a `sealed record` implementing `IDomainEvent`, named
  `{Aggregate}{WhatHappened}DomainEvent`, in the aggregate's `DomainEvents/` folder, carrying typed
  identifiers and value objects.
- Raise it with `AddDomainEvent`, only when something actually changed. `Trainer.Edit` compares
  with the value objects' equality and raises a fact per attribute that moved.
- When the event needs the former state, build it before assigning: `Training.TransferTo` raises
  the transfer with both owners, then reassigns.
- A reaction runs inside the save and commits with it. The aggregate raises; it never dispatches.
- An event carries what a reader may be told, never what the domain keeps confidential: a session's
  cancellation carries its `CancellationCause`, never its `CancellationNote` (ADR 0132,
  `NoFact_CarriesAConfidentialNote`). Raise it where every road to the change passes:
  `TrainingSession.Cancel`, not each caller of it.

## 7. No data out

An aggregate answers whether a change was allowed. It is not a way of reading state
(`NoAggregate_ReturnsData`).

- A behavior never hands back what it displaced or produced. A caller that needs the former value
  reads the property before the call, as the photo use cases do (ADR 0021).
- Internal questions such as `TrainingSession.HasBegun` and `Enrollment.SeatOn` help the
  domain decide. They do not change state or expose a public read API.
- The one public exception is a boolean question that wears a domain specification, pinned by name in the
  rule's `SpecificationQuestions`: `Training.IsOwnedBy` (ADR 0028). A new question is a new decision
  and arrives there with its record.
- A value object may answer questions about itself, such as `EnrollmentPeriod.HasClosedAt(instant)`.
  The rule is about aggregates.

## 8. An entity inside an aggregate

`TrainingOccurrence` is the model: sealed, an `internal static` factory (`Plan`), `internal`
methods, reached and changed only through its root. The additional ADR 0130 check on
internal root behaviors is scoped to the root. `TrainingSession.PlanOccurrence` owns
the decision and answers `Result`. Never discard a result inside a collection callback.

## 9. Using the answer

- Use `Match` or `MatchAsync` when each branch produces an answer. Use `Switch` for
  effects when neither branch has to return an answer. Use `Bind` to continue only on
  success. Return the result directly when the caller needs exactly that outcome.
  Discarding an answer loses its errors, including inside `Tap` or a loop.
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
- The variable that keeps the answer is named `result`, or a name that ends in `Result` and says
  what was asked: `var erasureResult = trainer.MarkForDeletion();`. Not `erasure`, and not a
  participle such as `changed`, which reads as a fact where the variable may be a refusal
  (ADR 0131, held by `EveryLocalHoldingAResult_SaysResultInItsName`).
- Several parts that can each fail are collected with an `ErrorCollection`, so the caller gets
  every refusal at once rather than the first.

## 10. Tests

- Where: `tests/Catalog/TrainingHub.Shared.Catalog.Domain.Tests` and
  `tests/Scheduling/TrainingHub.Shared.Scheduling.Domain.Tests`, under the same folders as the
  domain.
- Build the starting state with what `Helpers/` already offers: `TrainingBuilder` and
  `TrainerBuilder` in the Catalog; `Sessions`, `PlannedSession`, `Deliveries`, `Prices`,
  `Moments`, `Cancellations`, `EnrollmentQuestions`, `Offers` and `ParticipantVerifications` in
  Scheduling.
- Assert the answer with `ShouldBeSuccess()`, `ShouldBeFailure()` and `ShouldContainError(code)`
  from `ResultAssertionExtensions`, and the state with AwesomeAssertions. `Assert.*` is refused by
  a rule (ADR 0007).
- For each refusal: the code, and that the state and the raised facts did not move. For the
  success: the new state and the fact raised.
- A fact is named `Behavior_Situation_Outcome`, as `Withhold_ATrainingAlreadyWithheld_IsRefused`
  is, and carries its XML summary.
- A rule about time is tested by handing instants, never by waiting or reading the clock.
