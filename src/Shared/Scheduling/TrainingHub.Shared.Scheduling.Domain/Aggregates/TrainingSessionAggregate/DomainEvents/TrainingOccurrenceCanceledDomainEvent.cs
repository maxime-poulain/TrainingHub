using TrainingHub.Shared.Common;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.TrainingSessionAggregate.ValueObjects;

namespace TrainingHub.Shared.Scheduling.Domain.Aggregates.TrainingSessionAggregate.DomainEvents;

/// <summary>
/// Raised when one occurrence of a published <see cref="TrainingSession"/> was called off and the
/// session goes on with the others (ADR 0194).
/// </summary>
/// <remarks>
/// It travels outward as <c>TrainingOccurrenceCanceledIntegrationEvent</c>, and the notices to the
/// participants and to the trainer who was to teach wait on it. It carries the cause and never the
/// note, which stays on the session.
/// </remarks>
/// <param name="TrainingSessionId">The session that goes on without the occurrence.</param>
/// <param name="TrainingId">The training the session delivers.</param>
/// <param name="TrainingOccurrenceId">The occurrence that was called off.</param>
/// <param name="TrainerId">The trainer responsible for the session.</param>
/// <param name="AssignedTrainerId">The trainer who was to teach it: the session's, or a colleague.</param>
/// <param name="Cause">Why it was called off.</param>
/// <param name="Schedule">When it was to take place.</param>
/// <param name="EndedReturnId">
/// The request to give the class back that this cancellation ended, or <see langword="null"/> when nobody was asked.
/// </param>
public sealed record TrainingOccurrenceCanceledDomainEvent(
    TrainingSessionId TrainingSessionId,
    TrainingId TrainingId,
    TrainingOccurrenceId TrainingOccurrenceId,
    TrainerId TrainerId,
    TrainerId AssignedTrainerId,
    CancellationCause Cause,
    OccurrenceSchedule Schedule,
    TrainerReplacementId? EndedReturnId = null) : IDomainEvent;
