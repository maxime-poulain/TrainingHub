namespace TrainingHub.Shared.Application.IntegrationEvents;

/// <summary>A decision on future teaching duties, without the reason for the absence.</summary>
public sealed record TrainerReplacementChangedIntegrationEvent(
    Guid TrainingSessionId, Guid TrainingId, Guid? ProposalId, Guid? CandidateId,
    Guid OwnerId, Guid? RequestedBy, string Outcome, DateTimeOffset FirstStart) : IntegrationEvent;
