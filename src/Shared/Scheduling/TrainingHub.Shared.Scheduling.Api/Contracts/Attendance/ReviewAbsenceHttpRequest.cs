namespace TrainingHub.Shared.Scheduling.Api.Contracts.Attendance;

/// <summary>The decision for one specific report.</summary>
public sealed class ReviewAbsenceHttpRequest
{
    /// <summary>Whether the administrator accepts the justification.</summary>
    public required bool Accepted { get; init; }

    /// <summary>Time of the report the administrator saw, to reject a stale review.</summary>
    public required DateTimeOffset ReportedAt { get; init; }
}
