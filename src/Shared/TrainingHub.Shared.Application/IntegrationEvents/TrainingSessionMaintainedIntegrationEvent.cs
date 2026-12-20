namespace TrainingHub.Shared.Application.IntegrationEvents;

/// <summary>
/// After the training left the catalog, Scheduling kept its published session for the people
/// already enrolled. The consumer reads the current schedule and recipients at delivery.
/// </summary>
/// <param name="TrainingSessionId">The session that continues as scheduled.</param>
public sealed record TrainingSessionMaintainedIntegrationEvent(Guid TrainingSessionId) : IntegrationEvent;
