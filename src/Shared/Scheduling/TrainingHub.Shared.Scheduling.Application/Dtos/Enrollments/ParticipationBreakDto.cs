namespace TrainingHub.Shared.Scheduling.Application.Dtos.Enrollments;

/// <summary>A participant's break from a session they stay enrolled in (ADR 0199).</summary>
public sealed record ParticipationBreakDto
{
    /// <summary>
    /// Where it stands: <c>Requested</c>, <c>Lapsed</c>, <c>Retracted</c>, <c>Refused</c>, <c>Approved</c> or <c>Ended</c>.
    /// </summary>
    public required string BreakStatus { get; init; }

    /// <summary>When the participant asked, which identifies the request.</summary>
    public required DateTimeOffset RequestedAt { get; init; }

    /// <summary>The occurrences to miss, earliest first, as they were shown when the participant asked.</summary>
    public required IReadOnlyList<BreakOccurrenceDto> Occurrences { get; init; }

    /// <summary>The occurrence the participant announced they would come back for, as it was shown.</summary>
    public required BreakOccurrenceDto ReturnOccurrence { get; init; }

    /// <summary>
    /// When participation resumes on the current dates: the first occurrence outside the break after
    /// it began, or <see langword="null"/> when none has a date.
    /// </summary>
    public DateTimeOffset? ResumesAt { get; init; }

    /// <summary>When the trainer answered, or <see langword="null"/>.</summary>
    public DateTimeOffset? DecidedAt { get; init; }

    /// <summary>When it stopped early, or <see langword="null"/>.</summary>
    public DateTimeOffset? EndedAt { get; init; }
}

/// <summary>One occurrence a request for a break named.</summary>
/// <param name="TrainingOccurrenceId">The occurrence.</param>
/// <param name="StartsAt">The start the participant was shown.</param>
public sealed record BreakOccurrenceDto(Guid TrainingOccurrenceId, DateTimeOffset StartsAt);
