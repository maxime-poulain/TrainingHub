namespace TrainingHub.Shared.Scheduling.Application.Dtos.Enrollments;

/// <summary>Only the current participant’s own evidence and latest receipt.</summary>
public sealed record AttendanceReceiptDto(Guid TrainingOccurrenceId, DateTimeOffset StartsAt,
    string CurrentMark, string? RequestedMark, DateTimeOffset? RequestedAt, DateTimeOffset? ReviewedAt,
    bool? Accepted, bool Appeal, bool CanRequest);
