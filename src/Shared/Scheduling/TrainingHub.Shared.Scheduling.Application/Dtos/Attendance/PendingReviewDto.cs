namespace TrainingHub.Shared.Scheduling.Application.Dtos.Attendance;

/// <summary>The current evidence beside the original request, without observations.</summary>
public sealed record PendingReviewDto(Guid TrainingOccurrenceId, DateTimeOffset StartsAt,
    Guid EnrollmentId, string? Firstname, string? Lastname, string OriginalMark, string CurrentMark,
    string RequestedMark, DateTimeOffset RequestedAt, bool Appeal, bool CanApprove, int MarkRevision);
