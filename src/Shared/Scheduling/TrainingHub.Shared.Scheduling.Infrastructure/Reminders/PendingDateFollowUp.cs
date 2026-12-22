using TrainingHub.Shared.Scheduling.Domain.Aggregates.TrainingSessionAggregate;

namespace TrainingHub.Shared.Scheduling.Infrastructure.Reminders;

/// <summary>
/// One line of the follow-up ledger: one postponement, and who was asked about it (ADR 0197).
/// </summary>
/// <remarks>
/// Keyed by the class, the instant it was postponed and whom it was for, so the database refuses a
/// second line whichever host writes it. A class dated and then postponed again is another
/// postponement, and starts over.
/// </remarks>
public sealed class PendingDateFollowUp
{
    /// <summary>Initializes a line of the ledger.</summary>
    /// <param name="trainingOccurrenceId">The class.</param>
    /// <param name="postponedAt">When it was postponed.</param>
    /// <param name="escalated">Whether the line is the administration's, rather than the trainer's.</param>
    /// <param name="recordedOn">When the line was written.</param>
    public PendingDateFollowUp(
        TrainingOccurrenceId trainingOccurrenceId, DateTimeOffset postponedAt, bool escalated, DateTimeOffset recordedOn)
    {
        TrainingOccurrenceId = trainingOccurrenceId;
        PostponedAt = postponedAt;
        Escalated = escalated;
        RecordedOn = recordedOn;
    }

    /// <summary>The class.</summary>
    public TrainingOccurrenceId TrainingOccurrenceId { get; private set; }

    /// <summary>When it was postponed.</summary>
    public DateTimeOffset PostponedAt { get; private set; }

    /// <summary>Whether the line is the administration's, rather than the trainer's.</summary>
    public bool Escalated { get; private set; }

    /// <summary>When the line was written: the administration's week counts from the trainer's line.</summary>
    public DateTimeOffset RecordedOn { get; private set; }
}
