namespace TrainingHub.Shared.Scheduling.Api.Contracts.TrainingSessions;

/// <summary>
/// One move of an occurrence, within <see cref="TrainingOccurrenceHttpResponse"/>.
/// </summary>
public sealed class OccurrenceRescheduleHttpResponse
{
    /// <summary>The instant the occurrence started before the move.</summary>
    public required DateTimeOffset PreviousStartsAt { get; init; }

    /// <summary>The instant the occurrence ended before the move.</summary>
    public required DateTimeOffset PreviousEndsAt { get; init; }

    /// <summary>The instant it starts after the move.</summary>
    public required DateTimeOffset StartsAt { get; init; }

    /// <summary>The instant it ends after the move.</summary>
    public required DateTimeOffset EndsAt { get; init; }

    /// <summary>Why it moved: <c>Planned</c> or <c>Unforeseen</c>.</summary>
    public required string Reason { get; init; }

    /// <summary>The instant the move was recorded.</summary>
    public required DateTimeOffset RescheduledAt { get; init; }

    /// <summary>What was written about the move, or absent when nothing was. Confidential.</summary>
    public string? Note { get; init; }

    /// <summary>When the old appointment was postponed without a date, if it never began.</summary>
    public DateTimeOffset? PostponedAt { get; init; }
}
