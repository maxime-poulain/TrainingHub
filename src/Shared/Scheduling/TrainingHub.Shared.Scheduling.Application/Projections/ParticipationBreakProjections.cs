using TrainingHub.Shared.Scheduling.Application.Dtos.Enrollments;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.EnrollmentAggregate;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.EnrollmentAggregate.ValueObjects;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.TrainingSessionAggregate;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.TrainingSessionAggregate.ValueObjects;

namespace TrainingHub.Shared.Scheduling.Application.Projections;

/// <summary>
/// What the reads say of a participant's break, in one place for both stacks (ADR 0199).
/// </summary>
public static class ParticipationBreakProjections
{
    /// <summary>Whether an approved break covers an occurrence. The seat stays the participant's.</summary>
    /// <param name="enrollment">The enrollment.</param>
    /// <param name="trainingOccurrenceId">The occurrence.</param>
    /// <returns>Whether nobody expects the participant there.</returns>
    public static bool IsOnBreakFor(this Enrollment enrollment, TrainingOccurrenceId trainingOccurrenceId)
    {
        ArgumentNullException.ThrowIfNull(enrollment);

        return enrollment.ParticipationBreaks.Any(taken => taken.Covers(trainingOccurrenceId));
    }

    /// <summary>
    /// The seat a participant is expected to use for an occurrence: none while they are on break for
    /// it, although <see cref="HeldSeats.SeatHeldOn"/> still answers the seat kept.
    /// </summary>
    /// <param name="enrollment">The enrollment.</param>
    /// <param name="trainingOccurrenceId">The occurrence.</param>
    /// <returns>The seat, or <see langword="null"/> when they declined it or are on break for it.</returns>
    public static DeliveryChoice? SeatExpectedOn(this Enrollment enrollment, TrainingOccurrenceId trainingOccurrenceId)
        => enrollment.IsOnBreakFor(trainingOccurrenceId) ? null : enrollment.SeatHeldOn(trainingOccurrenceId);

    /// <summary>Describes a break on the session's current dates.</summary>
    /// <param name="taken">The break.</param>
    /// <param name="yetToBegin">The occurrences that have not begun.</param>
    /// <param name="attended">The starts of the dated occurrences the participant attends outside any break.</param>
    /// <returns>The read model.</returns>
    internal static ParticipationBreakDto ToDto(
        this ParticipationBreak taken,
        IReadOnlyCollection<TrainingOccurrenceId> yetToBegin,
        IEnumerable<(TrainingOccurrenceId Id, DateTimeOffset StartsAt)> attended)
        => new()
        {
            BreakStatus = taken.StatusWith(yetToBegin).Name,
            RequestedAt = taken.RequestedAt,
            Occurrences = [.. taken.Occurrences.Select(ToDto)],
            ReturnOccurrence = ToDto(taken.ReturnOccurrence),
            ResumesAt = attended
                .Where(day => day.StartsAt > taken.Occurrences[0].StartsAt
                    && !taken.Occurrences.Any(missed => missed.TrainingOccurrenceId == day.Id && !taken.RestoredOccurrences.Contains(day.Id)))
                .Min(day => (DateTimeOffset?)day.StartsAt),
            DecidedAt = taken.Decision?.DecidedAt,
            EndedAt = taken.EndedAt
        };

    private static BreakOccurrenceDto ToDto(BreakOccurrence occurrence)
        => new(occurrence.TrainingOccurrenceId.Value, occurrence.StartsAt);
}
