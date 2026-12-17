namespace TrainingHub.Shared.Scheduling.Application.Dtos.Enrollments;

/// <summary>
/// The seat a participant holds for one occurrence they changed it for, as the trainer reads the
/// list (ADR 0142).
/// </summary>
public sealed class ParticipantSeatDto
{
    /// <summary>The occurrence.</summary>
    public required Guid TrainingOccurrenceId { get; init; }

    /// <summary>The seat held for it: <c>Onsite</c> or <c>Remote</c>.</summary>
    public required string Seat { get; init; }
}
