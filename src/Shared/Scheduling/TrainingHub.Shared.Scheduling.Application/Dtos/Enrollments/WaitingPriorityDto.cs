namespace TrainingHub.Shared.Scheduling.Application.Dtos.Enrollments;

/// <summary>The caller's priority in one training: the seat held for them, or their oldest valid request.</summary>
/// <param name="TrainingSessionId">The session that holds the seat, or the one they waited for.</param>
/// <param name="WaitingEntryId">Their request in that session.</param>
/// <param name="ExpiresAt">The exclusive deadline of the held seat, or <see langword="null"/> while nothing is held.</param>
/// <param name="PriorityUntil">
/// The exclusive end of the priority, or <see langword="null"/> while the session has not begun.
/// </param>
public sealed record WaitingPriorityDto(
    Guid TrainingSessionId, Guid WaitingEntryId, DateTimeOffset? ExpiresAt, DateTimeOffset? PriorityUntil);
