namespace TrainingHub.Shared.Scheduling.Api.Contracts.Enrollments;

/// <summary>A participant's break from a session they stay enrolled in. Their seat is kept throughout.</summary>
public sealed class ParticipationBreakHttpResponse
{
    /// <summary>
    /// Where it stands. <c>Requested</c>: the trainer has yet to answer and nothing has changed.
    /// <c>Lapsed</c>: nobody answered in time, and another may be requested. <c>Retracted</c>: taken
    /// back by the participant or ended with the enrollment. <c>Refused</c>. <c>Approved</c>: at least
    /// one class of the break is still ahead. <c>Ended</c>: none is, or the participant returned.
    /// </summary>
    public required string BreakStatus { get; init; }

    /// <summary>When the participant asked, which the trainer's decision sends back.</summary>
    public required DateTimeOffset RequestedAt { get; init; }

    /// <summary>The classes to miss, earliest first, as they were scheduled when the participant asked.</summary>
    public required IReadOnlyList<BreakOccurrenceHttpResponse> Occurrences { get; init; }

    /// <summary>The class the participant announced they would come back for, as it was scheduled then.</summary>
    public required BreakOccurrenceHttpResponse ReturnOccurrence { get; init; }

    /// <summary>
    /// When participation resumes on the current dates, whatever moved since: the first class outside
    /// the break. Null when no such class has a date.
    /// </summary>
    public DateTimeOffset? ResumesAt { get; init; }

    /// <summary>When the trainer answered, or null.</summary>
    public DateTimeOffset? DecidedAt { get; init; }

    /// <summary>When it stopped early, or null.</summary>
    public DateTimeOffset? EndedAt { get; init; }
}

/// <summary>One class a request for a break named.</summary>
public sealed class BreakOccurrenceHttpResponse
{
    /// <summary>The class, whose identity outlives a change of date.</summary>
    public required Guid TrainingOccurrenceId { get; init; }

    /// <summary>The start the participant was shown.</summary>
    public required DateTimeOffset StartsAt { get; init; }
}
