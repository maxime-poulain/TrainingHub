namespace TrainingHub.Shared.Scheduling.Application.Dtos.Attendance;

/// <summary>The administrator's input, without authority over the author or timestamp.</summary>
public sealed class AttendanceCorrectionRequest
{
    /// <summary>Mark displayed before confirmation.</summary>
    public required string ExpectedMark { get; init; }

    /// <summary>Replacement attendance mark.</summary>
    public required string Mark { get; init; }

    /// <summary>Confidential justification for this change.</summary>
    public required string Reason { get; init; }
}
