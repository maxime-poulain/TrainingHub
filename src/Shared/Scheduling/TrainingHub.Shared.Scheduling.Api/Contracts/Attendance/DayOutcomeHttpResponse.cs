namespace TrainingHub.Shared.Scheduling.Api.Contracts.Attendance;

/// <summary>
/// What became of a day (ADR 0145).
/// </summary>
public sealed class DayOutcomeHttpResponse
{
    /// <summary><c>Given</c>, <c>NotGiven</c>, <c>Interrupted</c> or <c>PresumedGiven</c>.</summary>
    public required string Kind { get; init; }

    /// <summary>When the outcome was recorded.</summary>
    public required DateTimeOffset RecordedAt { get; init; }

    /// <summary>The reason for <c>NotGiven</c>, or <see langword="null"/> for every other outcome.</summary>
    public string? Cause { get; init; }

    /// <summary>What the trainer wrote, or <see langword="null"/>. Confidential: only the trainer reads it.</summary>
    public string? Note { get; init; }

    /// <summary>Declared or corrected teaching time, excluding breaks. Zero is an explicit declaration.</summary>
    public int? TaughtMinutes { get; init; }
}
