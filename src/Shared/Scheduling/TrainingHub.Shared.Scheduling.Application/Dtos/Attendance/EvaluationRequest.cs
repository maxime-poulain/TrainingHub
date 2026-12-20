namespace TrainingHub.Shared.Scheduling.Application.Dtos.Attendance;

/// <summary>A trainer's complete assessment of one attendee.</summary>
public sealed class EvaluationRequest
{
    /// <summary>Grade out of ten, including zero.</summary>
    public required int Score { get; init; }

    /// <summary>Explanation of the score or conduct.</summary>
    public string? Comment { get; init; }

    /// <summary>Observed conduct for this occurrence alone.</summary>
    public IReadOnlyList<string> Motives { get; init; } = [];
}
