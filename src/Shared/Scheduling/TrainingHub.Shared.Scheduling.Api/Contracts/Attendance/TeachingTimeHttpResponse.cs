namespace TrainingHub.Shared.Scheduling.Api.Contracts.Attendance;

/// <summary>One occurrence whose teaching time can be reviewed without disclosing any participant.</summary>
public sealed class TeachingTimeHttpResponse
{
    /// <summary>The day to review.</summary>
    public required Guid TrainingOccurrenceId { get; init; }

    /// <summary>Session reference to distinguish simultaneous groups.</summary>
    public required Guid TrainingSessionId { get; init; }

    /// <summary>Training title when available.</summary>
    public string? TrainingTitle { get; init; }

    /// <summary>The scheduled start.</summary>
    public required DateTimeOffset StartsAt { get; init; }

    /// <summary>The scheduled end.</summary>
    public required DateTimeOffset EndsAt { get; init; }

    /// <summary>The original outcome, preserved on correction.</summary>
    public required string Kind { get; init; }

    /// <summary>Minutes on record, or null when the full duration is presumed.</summary>
    public int? TaughtMinutes { get; init; }
}
