using TrainingHub.Shared.Scheduling.Domain.Aggregates.EnrollmentAggregate;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.EnrollmentAggregate.ValueObjects;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.TrainingSessionAggregate;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.TrainingSessionAggregate.ValueObjects;

namespace TrainingHub.Shared.Scheduling.Application.Projections;

/// <summary>
/// The seat an enrollment holds for each occurrence, as the reads ask it (ADR 0142).
/// </summary>
/// <remarks>
/// The rule is the domain's, <see cref="OccurrenceSeatChange.SeatOn"/>: the seat of the last change
/// made for the occurrence, or the seat enrolled in, and none once the participant declined it
/// (ADR 0196). An aggregate hands no data back, so the reads ask
/// here, from what the enrollment exposes.
/// </remarks>
public static class HeldSeats
{
    /// <summary>
    /// Whether an enrollment's participant declined an occurrence, which gave their seat for it back.
    /// </summary>
    /// <param name="enrollment">The enrollment.</param>
    /// <param name="trainingOccurrenceId">The occurrence asked about.</param>
    /// <returns><see langword="true"/> once declined, for good (ADR 0196).</returns>
    public static bool HasDeclined(this Enrollment enrollment, TrainingOccurrenceId trainingOccurrenceId)
    {
        ArgumentNullException.ThrowIfNull(enrollment);

        return enrollment.DeclinedOccurrences.Any(declined => declined.TrainingOccurrenceId == trainingOccurrenceId);
    }

    /// <summary>
    /// The seat an enrollment holds for one occurrence.
    /// </summary>
    /// <param name="enrollment">The enrollment.</param>
    /// <param name="trainingOccurrenceId">The occurrence.</param>
    /// <returns>The seat held for that occurrence, or <see langword="null"/> once it was declined.</returns>
    public static DeliveryChoice? SeatHeldOn(this Enrollment enrollment, TrainingOccurrenceId trainingOccurrenceId)
    {
        ArgumentNullException.ThrowIfNull(enrollment);

        return enrollment.HasDeclined(trainingOccurrenceId)
            ? null
            : OccurrenceSeatChange.SeatOn(enrollment.SeatChanges, trainingOccurrenceId, enrollment.Seat);
    }
}
