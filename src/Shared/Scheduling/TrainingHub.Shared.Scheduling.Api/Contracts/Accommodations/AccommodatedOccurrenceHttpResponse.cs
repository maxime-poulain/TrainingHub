namespace TrainingHub.Shared.Scheduling.Api.Contracts.Accommodations;

/// <summary>One class an accommodation request is for.</summary>
public sealed class AccommodatedOccurrenceHttpResponse
{
    /// <summary>The occurrence.</summary>
    public required Guid OccurrenceId { get; init; }

    /// <summary>Its start.</summary>
    public required DateTimeOffset StartsAt { get; init; }

    /// <summary>Its end.</summary>
    public required DateTimeOffset EndsAt { get; init; }

    /// <summary>Whether it waits for a new date, so the one given no longer holds.</summary>
    public required bool AwaitsNewDate { get; init; }

    /// <summary>The seat the participant holds for it, <c>Onsite</c> or <c>Remote</c>.</summary>
    public required string Seat { get; init; }

    /// <summary>Whether the room they come to changed after they asked, so the request must be checked again.</summary>
    public required bool PlaceChanged { get; init; }
}
