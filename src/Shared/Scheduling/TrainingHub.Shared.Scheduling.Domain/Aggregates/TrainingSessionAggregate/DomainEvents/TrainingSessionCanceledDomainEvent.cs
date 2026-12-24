using TrainingHub.Shared.Common;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.TrainingSessionAggregate.ValueObjects;

namespace TrainingHub.Shared.Scheduling.Domain.Aggregates.TrainingSessionAggregate.DomainEvents;

/// <summary>
/// Raised when a <see cref="TrainingSession"/> has been called off, whoever decided it:
/// its trainer, or the system for a cause only the system records.
/// </summary>
/// <remarks>
/// Raised whenever the session records a cancellation, including a legacy draft with history (ADR 0165). Every
/// road to a cancellation announces it: the trainer's decision, a session below its minimum when
/// its enrollment closes (ADR 0121), and a training or a trainer leaving the catalog (ADR 0118).
/// It travels outward as <c>TrainingSessionCanceledIntegrationEvent</c>, and the notices to the
/// participants, to the trainer and to the colleagues who were still to teach wait on it (ADR 0132, NOT-55).
/// <para>
/// It carries the cause and never the note. The cause is a category precisely so that whatever
/// participants are told reads from it; the note may say why a trainer could not come, and stays
/// on the session (<see cref="CancellationNote"/>).
/// </para>
/// </remarks>
/// <param name="TrainingSessionId">The identifier of the canceled session.</param>
/// <param name="TrainingId">The training the session was planned for.</param>
/// <param name="TrainerId">The trainer who was to deliver it.</param>
/// <param name="Cause">Why it was called off.</param>
/// <param name="FirstOccurrence">When its first occurrence was to take place, the date its participants know it by.</param>
public sealed record TrainingSessionCanceledDomainEvent(
    TrainingSessionId TrainingSessionId,
    TrainingId TrainingId,
    TrainerId TrainerId,
    CancellationCause Cause,
    OccurrenceSchedule FirstOccurrence) : IDomainEvent;
