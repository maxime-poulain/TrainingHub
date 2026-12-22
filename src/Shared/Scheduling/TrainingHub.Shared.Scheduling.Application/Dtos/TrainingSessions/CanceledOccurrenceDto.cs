namespace TrainingHub.Shared.Scheduling.Application.Dtos.TrainingSessions;

/// <summary>
/// An occurrence called off while its session goes on, as its organizers read it (ADR 0194).
/// </summary>
public sealed record CanceledOccurrenceDto
{
    /// <summary>The occurrence.</summary>
    public required Guid Id { get; init; }

    /// <summary>When it was to start.</summary>
    public required DateTimeOffset StartsAt { get; init; }

    /// <summary>When it was to end.</summary>
    public required DateTimeOffset EndsAt { get; init; }

    /// <summary>Why it was called off.</summary>
    public required string Cause { get; init; }

    /// <summary>When it was called off.</summary>
    public required DateTimeOffset CanceledAt { get; init; }

    /// <summary>What the organizer wrote about it, never shown to a participant.</summary>
    public string? Note { get; init; }
}
