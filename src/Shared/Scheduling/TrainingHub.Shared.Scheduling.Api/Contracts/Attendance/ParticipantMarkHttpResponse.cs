namespace TrainingHub.Shared.Scheduling.Api.Contracts.Attendance;

/// <summary>One recorded mark without the rest of the roster.</summary>
public sealed class ParticipantMarkHttpResponse
{
    /// <summary>Occurrence on the existing sheet.</summary>
    public required Guid TrainingOccurrenceId { get; init; }

    /// <summary>Enrollment on that sheet.</summary>
    public required Guid EnrollmentId { get; init; }

    /// <summary>Training title when available.</summary>
    public string? TrainingTitle { get; init; }

    /// <summary>Current start of the occurrence.</summary>
    public required DateTimeOffset StartsAt { get; init; }

    /// <summary>Current end of the occurrence.</summary>
    public required DateTimeOffset EndsAt { get; init; }

    /// <summary>Recorded attendance mark.</summary>
    public required string Mark { get; init; }

    /// <summary>Whether the occurrence currently accepts administrative corrections.</summary>
    public required bool CanCorrect { get; init; }

    /// <summary>Verified minutes from complete evidence only. Null when none are known.</summary>
    public int? AttendedMinutes { get; init; }

    /// <summary>Time revisions without account identifiers or confidential reasons.</summary>
    public List<AttendanceTimeHttpResponse> Times { get; init; } = [];
}
