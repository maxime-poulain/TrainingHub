using TrainingHub.Shared.Common;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.TrainingSessionAggregate.ValueObjects;

namespace TrainingHub.Shared.Scheduling.Domain.Aggregates.TrainingSessionAggregate.DomainEvents;

/// <summary>
/// Raised when one occurrence of a published <see cref="TrainingSession"/> has been moved to another
/// date or other hours.
/// </summary>
/// <remarks>
/// Raised by the session, which is the root the move goes through, and not by the occurrence it
/// moves. It travels outward as <c>TrainingOccurrenceRescheduledIntegrationEvent</c>, and the notice
/// to the participants waits on it (ADR 0132).
/// <para>
/// It carries the two schedules and the category of the move, and neither the note nor the account
/// that moved it: the note may say why a trainer could not come, and travels on no event
/// (<see cref="RescheduleNote"/>).
/// </para>
/// </remarks>
/// <param name="TrainingSessionId">The identifier of the session whose occurrence was moved.</param>
/// <param name="TrainingId">The training the session is planned for.</param>
/// <param name="TrainingOccurrenceId">The occurrence that was moved.</param>
/// <param name="PreviousSchedule">When it was to take place.</param>
/// <param name="NewSchedule">When it takes place instead.</param>
/// <param name="Reason">Whether the move was planned or forced by something unforeseen.</param>
public sealed record TrainingOccurrenceRescheduledDomainEvent(
    TrainingSessionId TrainingSessionId,
    TrainingId TrainingId,
    TrainingOccurrenceId TrainingOccurrenceId,
    OccurrenceSchedule PreviousSchedule,
    OccurrenceSchedule NewSchedule,
    RescheduleReason Reason) : IDomainEvent;
