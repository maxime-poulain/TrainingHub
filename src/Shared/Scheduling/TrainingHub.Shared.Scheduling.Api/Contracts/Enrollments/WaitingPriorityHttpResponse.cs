namespace TrainingHub.Shared.Scheduling.Api.Contracts.Enrollments;

/// <summary>The caller's own priority in one training. Nobody else reads it.</summary>
public sealed class WaitingPriorityHttpResponse
{
    /// <summary>The session that holds the seat, or the one the caller waited for.</summary>
    public required Guid TrainingSessionId { get; init; }

    /// <summary>The caller's request in that session.</summary>
    public required Guid WaitingEntryId { get; init; }

    /// <summary>The exclusive deadline of the held seat, absent while nothing is held.</summary>
    public DateTimeOffset? ExpiresAt { get; init; }

    /// <summary>The exclusive end of the priority, absent while the session has not begun.</summary>
    public DateTimeOffset? PriorityUntil { get; init; }
}
