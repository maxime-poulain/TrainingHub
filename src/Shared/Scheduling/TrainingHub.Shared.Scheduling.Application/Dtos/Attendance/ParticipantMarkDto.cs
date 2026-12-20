namespace TrainingHub.Shared.Scheduling.Application.Dtos.Attendance;

/// <summary>The current mark on one day, without the trainer's private notes or the correction history.</summary>
public sealed class ParticipantMarkDto
{
    /// <summary>The day the participant attended or missed.</summary>
    public required Guid TrainingOccurrenceId { get; init; }

    /// <summary>The enrollment on that day's sheet.</summary>
    public required Guid EnrollmentId { get; init; }

    /// <summary>The catalog title, when still available.</summary>
    public string? TrainingTitle { get; init; }

    /// <summary>When the day starts.</summary>
    public required DateTimeOffset StartsAt { get; init; }

    /// <summary>When the day ends.</summary>
    public required DateTimeOffset EndsAt { get; init; }

    /// <summary>The recorded mark.</summary>
    public required string Mark { get; init; }

    /// <summary>Whether an administrator can correct the mark now.</summary>
    public required bool CanCorrect { get; init; }
}
