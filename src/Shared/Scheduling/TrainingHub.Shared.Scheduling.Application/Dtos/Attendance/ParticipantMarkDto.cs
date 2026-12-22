namespace TrainingHub.Shared.Scheduling.Application.Dtos.Attendance;

/// <summary>The current mark for one occurrence, without the trainer's private notes or the correction history.</summary>
public sealed class ParticipantMarkDto
{
    /// <summary>The occurrence the participant attended or missed.</summary>
    public required Guid TrainingOccurrenceId { get; init; }

    /// <summary>The enrollment on that occurrence's sheet.</summary>
    public required Guid EnrollmentId { get; init; }

    /// <summary>The catalog title, when still available.</summary>
    public string? TrainingTitle { get; init; }

    /// <summary>When the occurrence starts.</summary>
    public required DateTimeOffset StartsAt { get; init; }

    /// <summary>When the occurrence ends.</summary>
    public required DateTimeOffset EndsAt { get; init; }

    /// <summary>The recorded mark.</summary>
    public required string Mark { get; init; }

    /// <summary>Whether an administrator can correct the mark now.</summary>
    public required bool CanCorrect { get; init; }

    /// <summary>Verified minutes from complete evidence only. Null when none are known.</summary>
    public int? AttendedMinutes { get; init; }

    /// <summary>Time revisions without account identifiers or confidential reasons.</summary>
    public List<AttendanceTimeDto> Times { get; init; } = [];
}
