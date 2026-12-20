namespace TrainingHub.Shared.Scheduling.Application.Dtos.Attendance;

/// <summary>One correction in the trainer’s history.</summary>
public sealed class AttendanceCorrectionDto
{
    /// <summary>The mark that was replaced.</summary>
    public required string PreviousMark { get; init; }

    /// <summary>The replacement mark.</summary>
    public required string NewMark { get; init; }

    /// <summary>Whether this was an administrative correction.</summary>
    public required bool IsAdministrative { get; init; }

    /// <summary>When the change was made.</summary>
    public required DateTimeOffset CorrectedAt { get; init; }
}
