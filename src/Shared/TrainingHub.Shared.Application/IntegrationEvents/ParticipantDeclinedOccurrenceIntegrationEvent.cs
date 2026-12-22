namespace TrainingHub.Shared.Application.IntegrationEvents;

/// <summary>
/// A participant declined one class moved since they enrolled, and stays enrolled in the others.
/// </summary>
/// <remarks>
/// Scheduling stages it with the save that gave the seat back (ADR 0196). It carries the class as
/// it stood then, because a later move must not rewrite what was declined.
/// </remarks>
/// <param name="EnrollmentId">The enrollment, which goes on.</param>
/// <param name="TrainingSessionId">The session the class belongs to.</param>
/// <param name="TrainingOccurrenceId">The class declined.</param>
/// <param name="TrainingId">The training whose title identifies the class.</param>
/// <param name="TrainerId">The trainer responsible for the session.</param>
/// <param name="ParticipantId">The member's account.</param>
/// <param name="StartsAt">The start declined.</param>
/// <param name="EndsAt">When the class was to end then.</param>
public sealed record ParticipantDeclinedOccurrenceIntegrationEvent(
    Guid EnrollmentId,
    Guid TrainingSessionId,
    Guid TrainingOccurrenceId,
    Guid TrainingId,
    Guid TrainerId,
    Guid ParticipantId,
    DateTimeOffset StartsAt,
    DateTimeOffset EndsAt) : IntegrationEvent;
