using TrainingHub.Shared.Common;

namespace TrainingHub.Shared.Scheduling.Domain.Aggregates.TrainingSessionAggregate.ValueObjects;

/// <summary>
/// How a training session is delivered: in a room, in a remote room, or in both at once.
/// </summary>
/// <remarks>
/// A class rather than a C# <see langword="enum"/>, like <see cref="TrainingSessionStatus"/>
/// beside it.
/// </remarks>
public sealed class DeliveryMode : ValueObject
{
    /// <summary>
    /// Every participant comes to the place.
    /// </summary>
    public static readonly DeliveryMode Onsite = new("Onsite");

    /// <summary>
    /// Every participant joins the remote room.
    /// </summary>
    public static readonly DeliveryMode Remote = new("Remote");

    /// <summary>
    /// The same occurrences are followed from the place and from the remote room, each with a
    /// capacity of its own.
    /// </summary>
    public static readonly DeliveryMode Hybrid = new("Hybrid");

    /// <summary>
    /// The mode's name, as the domain spells it.
    /// </summary>
    public string Name { get; private init; }

    private DeliveryMode(string name)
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
    /// Returns the mode's name.
    /// </summary>
    public override string ToString() => Name;
}
