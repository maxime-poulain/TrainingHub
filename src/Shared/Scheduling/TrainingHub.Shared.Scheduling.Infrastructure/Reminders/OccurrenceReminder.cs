using TrainingHub.Shared.Scheduling.Domain.Aggregates.EnrollmentAggregate;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.TrainingSessionAggregate;

namespace TrainingHub.Shared.Scheduling.Infrastructure.Reminders;

/// <summary>
/// One line of the reminder ledger: the reminder of an occurrence, at a given start, settled for
/// an enrollment (ADR 0140).
/// </summary>
/// <remarks>
/// Bookkeeping about a delivery, not a part of the model: no aggregate holds it and no rule of the
/// domain reads it. Its key is the three things it joins, as the outbox's own ledger is keyed
/// (ADR 0034), and that key is the whole mechanism: a second line for the same reminder is refused
/// by the database, whichever host writes it. The start is part of the key because a moved
/// occurrence is owed a reminder of its new start.
/// </remarks>
public sealed class OccurrenceReminder
{
    /// <summary>
    /// Initializes a line of the ledger.
    /// </summary>
    /// <param name="enrollmentId">The enrollment whose holder the reminder is for.</param>
    /// <param name="trainingOccurrenceId">The occurrence the reminder is for.</param>
    /// <param name="startsAt">The start the reminder is for.</param>
    /// <param name="waived">Whether the reminder was settled by sending nothing.</param>
    /// <param name="recordedOn">When the line was written.</param>
    public OccurrenceReminder(
        EnrollmentId enrollmentId,
        TrainingOccurrenceId trainingOccurrenceId,
        DateTimeOffset startsAt,
        bool waived,
        DateTimeOffset recordedOn)
    {
        EnrollmentId = enrollmentId;
        TrainingOccurrenceId = trainingOccurrenceId;
        StartsAt = startsAt;
        Waived = waived;
        RecordedOn = recordedOn;
    }

    /// <summary>The enrollment whose holder the reminder is for.</summary>
    public EnrollmentId EnrollmentId { get; private set; }

    /// <summary>The occurrence the reminder is for.</summary>
    public TrainingOccurrenceId TrainingOccurrenceId { get; private set; }

    /// <summary>The start the reminder is for.</summary>
    public DateTimeOffset StartsAt { get; private set; }

    /// <summary>
    /// Whether the reminder was settled by sending nothing, because the seat was taken inside the
    /// lead time.
    /// </summary>
    public bool Waived { get; private set; }

    /// <summary>When the line was written.</summary>
    public DateTimeOffset RecordedOn { get; private set; }
}
