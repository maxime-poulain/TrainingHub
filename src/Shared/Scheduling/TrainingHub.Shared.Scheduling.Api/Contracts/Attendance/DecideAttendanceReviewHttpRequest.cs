namespace TrainingHub.Shared.Scheduling.Api.Contracts.Attendance;

/// <summary>Decide a pending challenge.</summary>
public sealed class DecideAttendanceReviewHttpRequest
{
    /// <summary>The submission being decided.</summary>
    public required DateTimeOffset RequestedAt { get; init; }

    /// <summary>Whether this is an appeal.</summary>
    public required bool Appeal { get; init; }

    /// <summary>The mark the administrator saw.</summary>
    public required string ExpectedMark { get; init; }

    /// <summary>Number of corrections when the administrator reviewed this mark.</summary>
    public required int ExpectedMarkRevision { get; init; }

    /// <summary>Whether to approve.</summary>
    public required bool Accepted { get; init; }

    /// <summary>Private reason for changing a mark.</summary>
    public string? Reason { get; init; }
}
