namespace TrainingHub.Shared.Scheduling.Api.Contracts.TrainingSessions;

/// <summary>
/// One move of a class to another place, as its organizers review it.
/// </summary>
public sealed class VenueChangeHttpResponse
{
    /// <summary>Where the class was to be held.</summary>
    public required OccurrenceVenueHttpResponse PreviousVenue { get; init; }

    /// <summary>Where it is held instead.</summary>
    public required OccurrenceVenueHttpResponse NewVenue { get; init; }

    /// <summary>Why. Confidential.</summary>
    public required string Reason { get; init; }

    /// <summary>When it was confirmed.</summary>
    public required DateTimeOffset ChangedAt { get; init; }

    /// <summary>Who confirmed it, in the teaching register and while their account has a name.</summary>
    public string? ChangedBy { get; init; }
}
