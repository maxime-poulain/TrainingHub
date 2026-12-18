namespace TrainingHub.Shared.Scheduling.Api.Contracts.Attendance;

/// <summary>
/// What became of a day (ADR 0145).
/// </summary>
public sealed class DayOutcomeHttpResponse
{
    /// <summary><c>Given</c>, <c>NotGiven</c> or <c>PresumedGiven</c>.</summary>
    public required string Kind { get; init; }

    /// <summary>When the outcome was recorded.</summary>
    public required DateTimeOffset RecordedAt { get; init; }

    /// <summary>Why the day was not given, or <see langword="null"/> for a day that was.</summary>
    public string? Cause { get; init; }

    /// <summary>What the trainer wrote, or <see langword="null"/>. Confidential: only the trainer reads it.</summary>
    public string? Note { get; init; }
}
