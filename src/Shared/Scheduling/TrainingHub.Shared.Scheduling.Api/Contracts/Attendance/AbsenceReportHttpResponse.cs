namespace TrainingHub.Shared.Scheduling.Api.Contracts.Attendance;

/// <summary>Advance warning for the assigned trainer. No medical information is collected.</summary>
public sealed class AbsenceReportHttpResponse
{
    /// <summary>The session.</summary>
    public required Guid TrainingSessionId { get; init; }

    /// <summary>The occurrence identified by the report.</summary>
    public required Guid TrainingOccurrenceId { get; init; }

    /// <summary>Current start.</summary>
    public required DateTimeOffset StartsAt { get; init; }

    /// <summary>Current end.</summary>
    public required DateTimeOffset EndsAt { get; init; }

    /// <summary>The participant's enrollment.</summary>
    public required Guid EnrollmentId { get; init; }

    /// <summary>The participant's first name, if known.</summary>
    public string? Firstname { get; init; }

    /// <summary>The participant's last name, if known.</summary>
    public string? Lastname { get; init; }

    /// <summary>Reported, Pending, Accepted or Rejected.</summary>
    public required string AbsenceStatus { get; init; }

    /// <summary>When the current declaration was made.</summary>
    public required DateTimeOffset ReportedAt { get; init; }

    /// <summary>Whether the request is pending and still within the review period.</summary>
    public required bool CanReview { get; init; }
}
