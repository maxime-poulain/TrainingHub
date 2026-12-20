using System.ComponentModel.DataAnnotations;

namespace TrainingHub.Shared.Scheduling.Api.Contracts.Attendance;

/// <summary>A trainer's complete assessment of one attendee.</summary>
public sealed class EvaluateParticipantHttpRequest
{
    /// <summary>Grade out of ten, including zero.</summary>
    public required int Score { get; init; }

    /// <summary>Explanation of the score or conduct.</summary>
    public string? Comment { get; init; }

    /// <summary>Observed conduct for this occurrence alone.</summary>
    [Required]
    public IReadOnlyList<string> Motives { get; init; } = [];
}
