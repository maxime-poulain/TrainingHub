namespace TrainingHub.Shared.Scheduling.Application.Factories;

/// <summary>
/// The parts of a place, as a trainer fills them in, before the domain judges them.
/// </summary>
/// <remarks>
/// What <see cref="DeliveryConfigurationFactory"/> builds a
/// <see cref="Domain.Aggregates.TrainingSessionAggregate.ValueObjects.TrainingLocation"/> from. Both
/// stacks hand it in — the layered service inside its request, a command among its values — so a
/// place is present exactly when one was sent, and is judged as a whole.
/// </remarks>
public sealed class TrainingLocationParts
{
    /// <summary>
    /// What the place is called, if it has a name.
    /// </summary>
    public string? VenueName { get; init; }

    /// <summary>The site-wide code of a managed physical room, when one is reserved.</summary>
    public string? RoomCode { get; init; }

    /// <summary>
    /// The street of the place, number included.
    /// </summary>
    public required string Street { get; init; }

    /// <summary>
    /// The postal code of the place.
    /// </summary>
    public required string PostalCode { get; init; }

    /// <summary>
    /// The city of the place.
    /// </summary>
    public required string City { get; init; }

    /// <summary>
    /// What a participant needs to know to get into the place, if anything.
    /// </summary>
    public string? AccessInstructions { get; init; }
}
