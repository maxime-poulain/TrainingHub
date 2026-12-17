using TrainingHub.Shared.Common;
using TrainingHub.Shared.Common.Results;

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

    /// <summary>
    /// The other kind of seat: the remote room for a seat in the room, and the reverse.
    /// </summary>
    public DeliveryChoice Other => this == Onsite ? Remote : Onsite;

    private DeliveryChoice(string name)
    {
        Name = name;
    }

    private static readonly DeliveryChoice[] All = [Onsite, Remote];

    /// <summary>
    /// Resolves a seat from the name a participant asked for.
    /// </summary>
    /// <remarks>
    /// The counterpart of <see cref="FromName"/> for a name that comes from a request: asking for a
    /// seat that does not exist is a refusal the participant is told about. Whether the session
    /// offers that seat is the session's to say, when the seat is reserved.
    /// </remarks>
    /// <param name="name">The name asked for, matched exactly.</param>
    /// <returns>The seat, or the refusal of a name the domain does not know.</returns>
    public static Result<DeliveryChoice> Create(string name)
    {
        var choice = Array.Find(All, candidate => candidate.Name.Equals(name, StringComparison.Ordinal));

        return choice is null
            ? Result<DeliveryChoice>.Failure(TrainingSessionErrorCodes.UnknownSeat,
                $"'{name}' is not a seat: a participant takes an Onsite or a Remote seat.")
            : Result<DeliveryChoice>.Success(choice);
    }

    /// <summary>
    /// Resolves a seat from the exact name stored for it.
    /// </summary>
    /// <param name="name">The stored name.</param>
    /// <returns>The seat that name spells.</returns>
    /// <exception cref="ArgumentOutOfRangeException">No seat answers to the name: the row was changed outside the application.</exception>
    public static DeliveryChoice FromName(string name)
        => Array.Find(All, choice => choice.Name.Equals(name, StringComparison.Ordinal))
           ?? throw new ArgumentOutOfRangeException(nameof(name), name, "No seat answers to that name.");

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
