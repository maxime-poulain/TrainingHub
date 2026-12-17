namespace TrainingHub.Shared.Scheduling.Api.Contracts.Enrollments;

/// <summary>
/// The seat a participant holds for one occurrence they changed it for, on a session's roster
/// (ADR 0142).
/// </summary>
public sealed class ParticipantSeatHttpResponse
{
    /// <summary>The occurrence.</summary>
    public required Guid TrainingOccurrenceId { get; init; }

    /// <summary>The seat held for it: <c>Onsite</c> or <c>Remote</c>.</summary>
    public required string Seat { get; init; }
}
