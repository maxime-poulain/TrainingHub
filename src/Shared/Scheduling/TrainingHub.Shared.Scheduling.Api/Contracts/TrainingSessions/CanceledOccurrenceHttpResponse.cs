namespace TrainingHub.Shared.Scheduling.Api.Contracts.TrainingSessions;

/// <summary>
/// An occurrence called off while its session goes on, as its organizers read it (ADR 0194).
/// </summary>
public sealed class CanceledOccurrenceHttpResponse
{
    /// <summary>The occurrence.</summary>
    public required Guid Id { get; init; }

    /// <summary>When it was to start.</summary>
    public required DateTimeOffset StartsAt { get; init; }

    /// <summary>When it was to end.</summary>
    public required DateTimeOffset EndsAt { get; init; }

    /// <summary>
    /// Why: <c>TrainerUnavailable</c>, <c>VenueUnavailable</c>, <c>InsufficientDemand</c> or <c>Other</c>.
    /// </summary>
    public required string Cause { get; init; }

    /// <summary>The instant it was called off.</summary>
    public required DateTimeOffset CanceledAt { get; init; }

    /// <summary>What the organizer wrote about it, or absent when nothing was. Confidential.</summary>
    public string? Note { get; init; }
}
