namespace TrainingHub.Shared.Scheduling.Application.Dtos.Attendance;

/// <summary>Advance warning for the assigned trainer. No medical information is collected.</summary>
/// <param name="TrainingSessionId">The session.</param>
/// <param name="TrainingOccurrenceId">The occurrence identified by the report.</param>
/// <param name="StartsAt">Current start.</param>
/// <param name="EndsAt">Current end.</param>
/// <param name="EnrollmentId">The participant's enrollment.</param>
/// <param name="Firstname">The participant's first name, if known.</param>
/// <param name="Lastname">The participant's last name, if known.</param>
/// <param name="AbsenceStatus">Reported, Pending, Accepted or Rejected.</param>
/// <param name="ReportedAt">When the current declaration was made.</param>
/// <param name="CanReview">Whether the request is pending and still within the review period.</param>
public sealed record AbsenceReportDto(
    Guid TrainingSessionId,
    Guid TrainingOccurrenceId,
    DateTimeOffset StartsAt,
    DateTimeOffset EndsAt,
    Guid EnrollmentId,
    string? Firstname,
    string? Lastname,
    string AbsenceStatus,
    DateTimeOffset ReportedAt,
    bool CanReview);
