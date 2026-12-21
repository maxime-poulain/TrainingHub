namespace TrainingHub.Shared.Application.IntegrationEvents;

/// <summary>A participant permanently left a session taught by the named trainer.</summary>
public sealed record ParticipantLeftIntegrationEvent(
    Guid EnrollmentId,
    Guid TrainingSessionId,
    Guid TrainingId,
    Guid TrainerId,
    Guid ParticipantId,
    DateTimeOffset LeftAt) : IntegrationEvent;
