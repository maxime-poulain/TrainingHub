namespace TrainingHub.Shared.Application.IntegrationEvents;

/// <summary>
/// A participant asked to miss some classes of a session while keeping their seat (ADR 0199).
/// </summary>
/// <remarks>Scheduling stages it with the save that recorded the request. Nothing has changed yet.</remarks>
/// <param name="EnrollmentId">The enrollment, which goes on.</param>
/// <param name="TrainingSessionId">The session, whose page answers the request.</param>
/// <param name="TrainingId">The training whose title identifies the session.</param>
/// <param name="TrainerId">The trainer who answers.</param>
/// <param name="ParticipantId">The member's account.</param>
/// <param name="MissedClasses">How many classes the break would cover.</param>
/// <param name="FirstMissedStart">The start of the first one.</param>
/// <param name="ReturnStart">The start of the class the participant would come back for.</param>
public sealed record ParticipationBreakRequestedIntegrationEvent(
    Guid EnrollmentId,
    Guid TrainingSessionId,
    Guid TrainingId,
    Guid TrainerId,
    Guid ParticipantId,
    int MissedClasses,
    DateTimeOffset FirstMissedStart,
    DateTimeOffset ReturnStart) : IntegrationEvent;
