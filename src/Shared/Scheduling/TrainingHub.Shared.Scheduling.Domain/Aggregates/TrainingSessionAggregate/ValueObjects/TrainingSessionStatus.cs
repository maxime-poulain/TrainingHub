using TrainingHub.Shared.Common;

namespace TrainingHub.Shared.Scheduling.Domain.Aggregates.TrainingSessionAggregate.ValueObjects;

/// <summary>
/// Where a training session stands: being prepared, offered for enrollment, or called off.
/// </summary>
/// <remarks>
/// A class rather than a C# <see langword="enum"/>: the ubiquitous language names a type, and a
/// field of an enum is not one. There is no <c>Completed</c> here yet: what proves that a session
/// was delivered is not decided, and a state nothing can enter is not a state.
/// </remarks>
public sealed class TrainingSessionStatus : ValueObject
{
    /// <summary>
    /// The session is being prepared by its trainer. Nobody else sees it and everything about it
    /// may still change. A session is born here.
    /// </summary>
    public static readonly TrainingSessionStatus Draft = new("Draft");

    /// <summary>
    /// The session is offered: it can be enrolled in while its enrollment period is open.
    /// </summary>
    public static readonly TrainingSessionStatus Published = new("Published");

    /// <summary>
    /// The session was called off after it was published. Nothing about it changes anymore.
    /// </summary>
    public static readonly TrainingSessionStatus Canceled = new("Canceled");

    /// <summary>
    /// The status's name, as the domain spells it.
    /// </summary>
    public string Name { get; private init; }

    private TrainingSessionStatus(string name)
    {
        Name = name;
    }

    /// <summary>
    /// Yields the parts this value is compared by.
    /// </summary>
    protected override IEnumerable<object?> GetEqualityComponents()
    {
        yield return Name;
    }

    /// <summary>
    /// Returns the status's name.
    /// </summary>
    public override string ToString() => Name;
}
