using TrainingHub.Shared.Common;

namespace TrainingHub.Shared.Scheduling.Domain.Aggregates.TrainingSessionAggregate.ValueObjects;

/// <summary>
/// The kind of seat a participant takes: one in the room, or one in the remote room.
/// </summary>
/// <remarks>
/// Not a <see cref="DeliveryMode"/>: a session can be hybrid, a seat cannot. Two types keep a
/// hybrid seat from being expressible at all.
/// </remarks>
public sealed class DeliveryChoice : ValueObject
{
    /// <summary>
    /// A seat in the room.
    /// </summary>
    public static readonly DeliveryChoice Onsite = new("Onsite");

    /// <summary>
    /// A seat in the remote room.
    /// </summary>
    public static readonly DeliveryChoice Remote = new("Remote");

    /// <summary>
    /// The choice's name, as the domain spells it.
    /// </summary>
    public string Name { get; private init; }

    private DeliveryChoice(string name)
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
    /// Returns the choice's name.
    /// </summary>
    public override string ToString() => Name;
}
