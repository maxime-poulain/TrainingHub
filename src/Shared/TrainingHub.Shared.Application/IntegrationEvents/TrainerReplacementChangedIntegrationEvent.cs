namespace TrainingHub.Shared.Application.IntegrationEvents;

/// <summary>A decision on future teaching duties, without the reason for the absence.</summary>
/// <remarks>
/// For a postponement, <paramref name="CandidateId"/> is the colleague who held the class and
/// <paramref name="ProposalId"/> the request to give it back that ended with it. Both are absent when nobody held
/// it, and from the facts stored before the colleague was told (NOT-54).
/// </remarks>
public sealed record TrainerReplacementChangedIntegrationEvent(
    Guid TrainingSessionId, Guid TrainingId, Guid? ProposalId, Guid? CandidateId,
    Guid OwnerId, Guid? RequestedBy, string Outcome, DateTimeOffset FirstStart) : IntegrationEvent;
