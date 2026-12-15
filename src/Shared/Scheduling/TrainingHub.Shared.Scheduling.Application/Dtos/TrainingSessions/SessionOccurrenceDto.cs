namespace TrainingHub.Shared.Scheduling.Application.Dtos.TrainingSessions;

/// <summary>
/// When one occurrence of a session takes place, and nothing of its history: what a visitor and a
/// participant read, where the trainer reads <see cref="TrainingOccurrenceDto"/>.
/// </summary>
public sealed class SessionOccurrenceDto
{
    /// <summary>When it starts.</summary>
    public required DateTimeOffset StartsAt { get; init; }

    /// <summary>When it ends.</summary>
    public required DateTimeOffset EndsAt { get; init; }
}
