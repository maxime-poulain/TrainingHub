namespace TrainingHub.Shared.Application.IntegrationEvents;

/// <summary>Scheduling has settled every occurrence of the session.</summary>
/// <param name="TrainingSessionId">The session whose participants can now be thanked.</param>
public sealed record TrainingSessionCompletedIntegrationEvent(Guid TrainingSessionId) : IntegrationEvent;
