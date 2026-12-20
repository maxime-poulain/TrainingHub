namespace TrainingHub.Shared.Application.IntegrationEvents;

/// <summary>A trainer refused an enrollment. The justification stays inside Scheduling.</summary>
/// <param name="EnrollmentId">The enrollment that ended.</param>
/// <param name="TrainingSessionId">The session that recovered its seat.</param>
/// <param name="TrainingId">The training to name.</param>
/// <param name="TrainerId">The contact in the public catalog.</param>
/// <param name="ParticipantId">The sole recipient of the notice.</param>
public sealed record EnrollmentRefusedIntegrationEvent(
    Guid EnrollmentId,
    Guid TrainingSessionId,
    Guid TrainingId,
    Guid TrainerId,
    Guid ParticipantId) : IntegrationEvent;
