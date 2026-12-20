namespace TrainingHub.Shared.Scheduling.Application.Dtos.Attendance;

/// <summary>One attendee on a scheduled occurrence, including occurrences still awaiting a grade.</summary>
/// <param name="TrainingOccurrenceId">The occurrence assessed.</param>
/// <param name="StartsAt">Scheduled start.</param>
/// <param name="Deadline">Exclusive end of the evaluation window.</param>
/// <param name="EnrollmentId">The enrollment being assessed.</param>
/// <param name="Firstname">Current first name, when available.</param>
/// <param name="Lastname">Current last name, when available.</param>
public sealed record ParticipantEvaluationDto(
    Guid TrainingOccurrenceId,
    DateTimeOffset StartsAt,
    DateTimeOffset Deadline,
    Guid EnrollmentId,
    string? Firstname,
    string? Lastname)
{
    /// <summary>Whether the window is open for this attendee.</summary>
    public required bool CanEvaluate { get; init; }

    /// <summary>Only a recorded grade can be provisional.</summary>
    public bool IsProvisional => CanEvaluate && Score.HasValue;

    /// <summary>Current grade, or null when missing.</summary>
    public int? Score { get; init; }

    /// <summary>Current explanation.</summary>
    public string? Comment { get; init; }

    /// <summary>Observed conduct.</summary>
    public required IReadOnlyList<string> Motives { get; init; }

    /// <summary>Whether conduct or the score makes this entry negative.</summary>
    public required bool IsNegative { get; init; }

    /// <summary>Mean of recorded grades for this enrollment.</summary>
    public decimal? Average { get; init; }

    /// <summary>Number of grades in the mean.</summary>
    public required int GradeCount { get; init; }
}
