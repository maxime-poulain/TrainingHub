namespace TrainingHub.Shared.Scheduling.Api.Contracts.Attendance;

/// <summary>One correction in the trainer’s history.</summary>
public sealed class AttendanceCorrectionHttpResponse
{
    /// <summary>The mark that was replaced.</summary>
    public required string PreviousMark { get; init; }

    /// <summary>The replacement mark.</summary>
    public required string NewMark { get; init; }

    /// <summary>The role of the author, without account details.</summary>
    public required string AuthorRole { get; init; }

    /// <summary>When the change was made.</summary>
    public required DateTimeOffset CorrectedAt { get; init; }
}
