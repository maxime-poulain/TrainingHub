namespace TrainingHub.Shared.Scheduling.Api.Contracts.Enrollments;

/// <summary>Request review of a mark on the caller’s enrollment.</summary>
public sealed class RequestAttendanceReviewHttpRequest
{
    /// <summary>The proposed mark.</summary>
    public required string RequestedMark { get; init; }

    /// <summary>Whether this is an appeal.</summary>
    public required bool Appeal { get; init; }
}
