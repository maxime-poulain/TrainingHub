using TrainingHub.Shared.Scheduling.Domain.Aggregates.EnrollmentAggregate;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.EnrollmentAggregate.ValueObjects;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.TrainingSessionAggregate;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.TrainingSessionAggregate.ValueObjects;

namespace TrainingHub.Shared.Scheduling.Application.Projections;

/// <summary>
/// The seat an enrollment holds day by day, as the reads ask it (ADR 0142).
/// </summary>
/// <remarks>
/// The rule is the domain's, <see cref="OccurrenceSeatChange.SeatOn"/>: the seat of the last change
/// made for the day, or the seat enrolled in. An aggregate hands no data back, so the reads ask
/// here, from what the enrollment exposes.
/// </remarks>
public static class HeldSeats
{
    /// <summary>
    /// The seat an enrollment holds for one occurrence.
    /// </summary>
    /// <param name="enrollment">The enrollment.</param>
    /// <param name="trainingOccurrenceId">The occurrence.</param>
    /// <returns>The seat held that day.</returns>
    public static DeliveryChoice SeatHeldOn(this Enrollment enrollment, TrainingOccurrenceId trainingOccurrenceId)
    {
        ArgumentNullException.ThrowIfNull(enrollment);

        return OccurrenceSeatChange.SeatOn(enrollment.SeatChanges, trainingOccurrenceId, enrollment.Seat);
    }

    /// <summary>
    /// The kinds of seat an enrollment holds over the days of its session: one, or both for a
    /// participant who follows some days in the room and others remotely.
    /// </summary>
    /// <param name="enrollment">The enrollment.</param>
    /// <param name="trainingOccurrenceIds">The occurrences of its session.</param>
    /// <returns>The names of the seats held, each once.</returns>
    public static IReadOnlyCollection<string> SeatsHeldOver(
        this Enrollment enrollment,
        IEnumerable<TrainingOccurrenceId> trainingOccurrenceIds)
    {
        ArgumentNullException.ThrowIfNull(trainingOccurrenceIds);

        return [.. trainingOccurrenceIds.Select(day => enrollment.SeatHeldOn(day).Name).Distinct()];
    }
}
