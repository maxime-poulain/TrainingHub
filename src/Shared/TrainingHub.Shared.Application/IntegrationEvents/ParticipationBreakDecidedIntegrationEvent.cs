namespace TrainingHub.Shared.Application.IntegrationEvents;

/// <summary>
/// The trainer responsible for a session answered a participant's request for a break (ADR 0199).
/// </summary>
/// <remarks>Scheduling stages it with the save that recorded the answer.</remarks>
/// <param name="EnrollmentId">The enrollment, which goes on whatever the answer.</param>
/// <param name="TrainingSessionId">The session.</param>
/// <param name="TrainingId">The training whose title identifies the session.</param>
/// <param name="ParticipantId">The member's account.</param>
/// <param name="Approved">Whether the break was approved.</param>
/// <param name="MissedClasses">How many classes the request covered.</param>
/// <param name="FirstMissedStart">The start of the first one.</param>
/// <param name="ReturnStart">The start of the class the participant comes back for.</param>
public sealed record ParticipationBreakDecidedIntegrationEvent(
    Guid EnrollmentId,
    Guid TrainingSessionId,
    Guid TrainingId,
    Guid ParticipantId,
    bool Approved,
    int MissedClasses,
    DateTimeOffset FirstMissedStart,
    DateTimeOffset ReturnStart) : IntegrationEvent;
