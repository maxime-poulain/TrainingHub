namespace TrainingHub.Shared.Scheduling.Api.Contracts.Attendance;

/// <summary>A justified replacement of an existing mark.</summary>
public sealed class CorrectAttendanceMarkHttpRequest
{
    /// <summary>Mark displayed before confirmation.</summary>
    public required string ExpectedMark { get; init; }

    /// <summary>Replacement attendance mark.</summary>
    public required string Mark { get; init; }

    /// <summary>Confidential justification for this change.</summary>
    public required string Reason { get; init; }
}
