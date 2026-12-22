using TrainingHub.Shared.Common;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.TrainingSessionAggregate.ValueObjects;

namespace TrainingHub.Shared.Scheduling.Domain.Aggregates.TrainingSessionAggregate.DomainEvents;

/// <summary>
/// One occurrence of a published session is held in another place (ADR 0195).
/// </summary>
/// <remarks>
/// It travels outward as <c>TrainingOccurrenceVenueChangedIntegrationEvent</c>, which keeps neither
/// the address nor the reason: a consumer reads the place when it writes, so a second move is never
/// announced with the address of the first.
/// </remarks>
/// <param name="TrainingSessionId">The session.</param>
/// <param name="TrainingId">The training it delivers.</param>
/// <param name="TrainingOccurrenceId">The occurrence that moves.</param>
/// <param name="TrainerId">The trainer responsible for the session.</param>
/// <param name="AssignedTrainerId">The trainer who teaches the occurrence: the same one, or a colleague.</param>
/// <param name="Change">The move. Its instant tells it from a later one.</param>
public sealed record TrainingOccurrenceVenueChangedDomainEvent(
    TrainingSessionId TrainingSessionId,
    TrainingId TrainingId,
    TrainingOccurrenceId TrainingOccurrenceId,
    TrainerId TrainerId,
    TrainerId AssignedTrainerId,
    VenueChange Change) : IDomainEvent;
