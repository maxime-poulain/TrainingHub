using TrainingHub.Shared.Common;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.TrainingSessionAggregate.ValueObjects;

namespace TrainingHub.Shared.Scheduling.Domain.Aggregates.TrainingSessionAggregate.DomainEvents;

/// <summary>A replacement was requested or settled. No personal reason is collected.</summary>
/// <remarks>
/// A postponement names the colleague who held the class, if any, and the request to give it back that it ended (NOT-54).
/// </remarks>
public sealed record TrainerReplacementChangedDomainEvent(
    TrainingSessionId SessionId, TrainingId TrainingId, TrainerReplacementId? ProposalId,
    TrainerId? CandidateId, TrainerId OwnerId, UserId? RequestedBy, ReplacementOutcome Outcome, OccurrenceSchedule FirstSlot,
    TrainingOccurrenceId? TrainingOccurrenceId = null, TrainerId? CalendarToRelease = null) : IDomainEvent;
