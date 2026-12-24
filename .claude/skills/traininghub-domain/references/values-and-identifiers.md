# Value objects, identifiers and error codes

How a value, an identifier and a refusal are declared. The neighbor named on each line holds the
real code, and it wins if this page ever disagrees with it.

## Contents

1. A value object
2. A value made of several parts
3. A value of a closed set
4. A typed identifier
5. Error codes
6. What never to write

## 1. A value object

Before adding a primitive parameter, try exchanging it with another of the same type.
A room's `Capacity` and a session's `MinimumParticipants` are both counts, yet swapping
them changes the rule. Give each its own factory and validation. Give the session's
identity a `TrainingSessionId`. Keep the transport representation in the contract.

Test the relationship on `TrainingSession`, which calls `DeliveryConfiguration.CanSeat`.
With two seats and a minimum of three, onsite-only delivery must be refused. With remote
access the same minimum is possible. Neither count alone can decide that rule.

`MinimumParticipants` is the smallest complete example.

```csharp
public sealed class MinimumParticipants : ValueObject
{
    public const int Minimum = 1;

    public int Count { get; private init; }

    private MinimumParticipants(int count)
    {
        Count = count;
    }

    public static Result<MinimumParticipants> Create(int count)
    {
        if (count < Minimum)
        {
            return Result<MinimumParticipants>.Failure(TrainingSessionErrorCodes.InvalidMinimumParticipants,
                "A minimum number of participants is at least one.");
        }

        return Result<MinimumParticipants>.Success(new MinimumParticipants(count));
    }

    protected override IEnumerable<object?> GetEqualityComponents()
    {
        yield return Count;
    }
}
```

- Sealed, deriving `ValueObject`, in the `ValueObjects/` folder of the aggregate that uses it.
- **One private constructor, and nothing else builds it**
  (`EveryValueObject_DeclaresOnePrivateConstructor`). The mapping adapts to this; never add a
  constructor for EF Core. See the `traininghub-persistence` skill.
- **A factory that can refuse, answering `Result<T>`.** The refusal names a code of the owning
  aggregate and says the rule as a sentence.
- Properties are `{ get; private init; }`.
- `GetEqualityComponents` yields every property, in order. Equality is by value; never override
  `Equals` or `GetHashCode`, the base seals them.
- A limit is a public constant on the value object, so the message and the test read one number.
- The factory normalizes as well as checks: `EnrollmentPeriod.Create` stores both moments in UTC.
- A second factory is welcome when the outside world speaks another shape, as
  `EnrollmentPeriod.CreateInBrusselsTime` does. It ends by calling the first one, so the rules are
  written once.
- A value object may answer a question about itself, such as `HasClosedAt(instant)`. It is handed
  the instant; it never reads a clock.

## 2. A value made of several parts

`DeliveryConfiguration` is the model: its parts are value objects already valid, and its factory
holds the rules across them.

- The factory takes the parts as value objects, never their primitives.
- It collects every refusal in an `ErrorCollection` and answers `errors.ToResult(value)`, so a
  caller gets all of them at once.
- A part that does not apply is `null`, and the factory refuses both a missing part that is needed
  and a part given that has no use.
- Building parts from primitives in the application layer follows the same idea: collect, then
  `errors.Match(...)`, as `EnrollmentPeriod.CreateInBrusselsTime` does.

## 3. A value of a closed set

`TrainingStatus` is the model.

- A sealed `ValueObject` with a private constructor, one `public static readonly` instance per
  value, and a private list of all of them.
- It is stored and compared by its `Name`.
- `FromName` throws `ArgumentOutOfRangeException` for a name nothing answers to: an unknown name
  comes from a stored row or from code, never from a user, so it is not a `Result`.
- **A set a person names also has a factory that refuses**, answering `Result<T>` with the
  aggregate's code: `NotGivenCause.Choose` (`AttendanceSheet.UnknownCause`), `AttendanceMark.Take`,
  which also refuses the `NotRecorded` no trainer takes, `CancellationCause.ChosenByTheTrainer`,
  `DeliveryChoice.Create`, `RescheduleReason.Create`. A set that a stored document holds inside a
  value object made of value objects is read back through a refusing factory too, so that the read
  fails naming its column: `AttendanceMark.Parse` accepts all four marks and has no `FromName`.
- Not an `enum`: an aggregate compares instances (`Status == TrainingStatus.Withheld`) and the
  stored word keeps its meaning when a value is added.

## 4. A typed identifier

```csharp
public sealed class TrainingId : EntityId<TrainingId>
{
    private TrainingId(Guid value) : base(value)
    {
    }
}
```

- `TrainingId.Create(guid)` wraps a value that exists; `TrainingId.Generate()` mints one.
  `EntityId<T>` builds its factory from the private constructor by reflection, which is why the
  constructor carries the `SuppressMessage` for IDE0051 with its justification. Copy that attribute
  from `TrainingId` as it stands.
- An identifier sits beside its aggregate, not in `ValueObjects/`.
- **A context names what another context owns with an identifier of its own.** Scheduling declares
  its own `TrainingId` and `TrainerId` at the root of its domain project, and never references the
  Catalog's.
- The identifier of an account is `UserId`, declared in the kernel and nowhere else (ADR 0112,
  `TheAccountIdentifier_IsDeclaredInTheKernel_AndNowhereElse`).
- A behavior takes `TrainerId`, never `Guid`. The application layer wraps the `Guid` it receives.

## 5. Error codes

Each aggregate owns the codes it raises (ADR 0015).

```csharp
public static class TrainingErrorCodes
{
    public static readonly ErrorCode AlreadyWithheld = new("Training.AlreadyWithheld");
}
```

- One static holder per aggregate, named `{Aggregate}ErrorCodes`, beside the aggregate. The codes
  of its value objects live there too.
- The value is `{Aggregate}.{WhatWasRefused}`; the field carries the second half
  (`EveryCode_IsDeclaredOnAHolder`, `EveryDomainCode_NamesItsOwner`, `NoTwoCodes_ShareAValue`).
- A code is never built where it is used (`NoCode_IsBuiltAtACallSite`).
- A code reaches clients as a string of the published contract, so renaming one breaks them. Name
  it for the rule, not for the method that happens to check it.
- The message is a full sentence a trainer could read, and it does not repeat the code. Write it, values
  interpolated, beside its code, and add its entry to `DomainErrorResources` in three languages. A
  helper that composes it answers an `ErrorSentence` (ADR 0218).
- The kernel's `ErrorCodes` belong to nobody: `NotFound`, `ConcurrencyConflict`, `Unspecified`.
  `ErrorCodes.Validation` belongs to the FluentValidation pipeline alone (ADR 0016). The domain
  never answers it.

## 6. What never to write

- A public constructor, or a second constructor of any visibility.
- A `record` or a `struct` as a value object. A struct always has a default value no factory
  approved.
- A factory that throws for a business refusal, or one that answers `null`.
- A primitive where a value object exists: `string title`, `Guid trainerId`, `decimal price`.
- An `enum` for a status.
- A code written as a string literal at the call site, or a code of another aggregate.
