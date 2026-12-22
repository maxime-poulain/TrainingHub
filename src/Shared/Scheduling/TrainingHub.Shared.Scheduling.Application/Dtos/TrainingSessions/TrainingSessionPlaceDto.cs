namespace TrainingHub.Shared.Scheduling.Application.Dtos.TrainingSessions;

/// <summary>
/// Where a training session is delivered on site, as its trainer reads it back.
/// </summary>
public sealed class TrainingSessionPlaceDto
{
    /// <summary>
    /// What the place is called, when it has a name.
    /// </summary>
    public string? VenueName { get; init; }

    /// <summary>The site-wide code of a managed physical room, when one is reserved.</summary>
    public string? RoomCode { get; init; }

    /// <summary>
    /// The street of the place, number included.
    /// </summary>
    public string Street { get; init; } = null!;

    /// <summary>
    /// The postal code of the place.
    /// </summary>
    public string PostalCode { get; init; } = null!;

    /// <summary>
    /// The city of the place.
    /// </summary>
    public string City { get; init; } = null!;

    /// <summary>
    /// How to get into the place, when anything needs saying.
    /// </summary>
    public string? AccessInstructions { get; init; }
}
