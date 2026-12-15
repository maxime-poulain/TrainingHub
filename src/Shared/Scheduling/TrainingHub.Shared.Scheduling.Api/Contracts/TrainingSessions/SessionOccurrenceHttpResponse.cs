namespace TrainingHub.Shared.Scheduling.Api.Contracts.TrainingSessions;

/// <summary>
/// When one occurrence of a session takes place, as a visitor and a participant read it.
/// </summary>
public sealed class SessionOccurrenceHttpResponse
{
    /// <summary>When it starts.</summary>
    public required DateTimeOffset StartsAt { get; init; }

    /// <summary>When it ends.</summary>
    public required DateTimeOffset EndsAt { get; init; }
}
