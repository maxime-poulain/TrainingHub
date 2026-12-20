namespace TrainingHub.Shared.Scheduling.Api.Contracts.Attendance;

/// <summary>Trainer-only evaluation data for a session.</summary>
public sealed class ParticipantEvaluationHttpResponse
{
    /// <summary>The day assessed.</summary>
    public required Guid TrainingOccurrenceId { get; init; }

    /// <summary>Scheduled start.</summary>
    public required DateTimeOffset StartsAt { get; init; }

    /// <summary>Exclusive end of the evaluation window.</summary>
    public required DateTimeOffset Deadline { get; init; }

    /// <summary>The enrollment being assessed.</summary>
    public required Guid EnrollmentId { get; init; }

    /// <summary>Current first name, when available.</summary>
    public string? Firstname { get; init; }

    /// <summary>Current last name, when available.</summary>
    public string? Lastname { get; init; }

    /// <summary>Whether the window is open for this attendee.</summary>
    public required bool CanEvaluate { get; init; }

    /// <summary>Whether the recorded evaluation is still open.</summary>
    public required bool IsProvisional { get; init; }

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
