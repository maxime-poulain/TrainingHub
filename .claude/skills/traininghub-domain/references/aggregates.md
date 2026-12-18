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

A static factory is the only way an aggregate comes to exist. What it answers follows whether it
can refuse:

- **It can refuse, or it asks a port: `Result<T>` or `Task<Result<T>>`.** `Training.CreateAsync`
  asks four ports and answers `Task<Result<Training>>`; `AttendanceSheet.Open` refuses without a
  port and answers `Result<AttendanceSheet>`.
- **It cannot refuse: the aggregate itself.** `Trainer.Create`, `TrainingSession.CreateDraft` and
  `TrainerCalendar.OpenFor` take parts that are already valid and carry no rule across them.

The factory takes value objects, one parameter each, not a parameter object of primitives: the
shape of what the application layer receives is none of the domain's business. It may also be handed
other aggregates the use case loaded, to read and never hold: `AttendanceSheet.Open` and
`OpenToPresume` read the session and its enrollments to copy the day's schedule and roster, and keep
only their identifiers. It raises the
`*CreatedDomainEvent` where one exists.

The rule of section 3 is about changing an aggregate that exists. It does not change what a factory
answers.

## 3. Every behavior answers a Result

**A method that changes an aggregate answers `Result`, or `Task<Result>` when it asks a port. This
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

- Never `void`, never the aggregate, never `Result<T>`, never a value.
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

- `NoAggregate_ReturnsData` still accepts `void`: it is about data handed back, and keeps that
  meaning. The rule on what a behavior answers is the one above.

## 4. A behavior nothing refuses today

Eight behaviors had no rule when ADR 0130 converted them, and their bodies are the models for one
that has none:

| Aggregate | Behavior |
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
- An event carries what a reader may be told, never what the domain keeps confidential: a session's
  cancellation carries its `CancellationCause`, never its `CancellationNote` (ADR 0132,
  `NoFact_CarriesAConfidentialNote`). Raise it where every road to the change passes:
  `TrainingSession.Cancel`, not each caller of it.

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
