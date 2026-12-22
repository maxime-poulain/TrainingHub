namespace TrainingHub.Shared.Application.IntegrationEvents;

/// <summary>
/// A participant came back before the end of their break (ADR 0199).
/// </summary>
/// <remarks>Scheduling stages it with the save that gave the classes back.</remarks>
/// <param name="EnrollmentId">The enrollment.</param>
/// <param name="TrainingSessionId">The session.</param>
/// <param name="TrainingId">The training whose title identifies the session.</param>
/// <param name="TrainerId">The trainer responsible for the session.</param>
/// <param name="ParticipantId">The member's account.</param>
/// <param name="RestoredClasses">How many classes they will attend after all.</param>
/// <param name="NextStart">The start of the first one, or <see langword="null"/> when none has a date.</param>
public sealed record ParticipantReturnedFromBreakIntegrationEvent(
    Guid EnrollmentId,
    Guid TrainingSessionId,
    Guid TrainingId,
    Guid TrainerId,
    Guid ParticipantId,
    int RestoredClasses,
    DateTimeOffset? NextStart) : IntegrationEvent;
