using TrainingHub.Shared.Common;
using TrainingHub.Shared.Common.Results;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.TrainingSessionAggregate;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.TrainingSessionAggregate.ValueObjects;

namespace TrainingHub.Shared.Scheduling.Domain.Aggregates.TrainerCalendarAggregate.ValueObjects;

/// <summary>
/// One stretch of a trainer's time that is spoken for: an occurrence of a session, and when it
/// takes place.
/// </summary>
/// <remarks>
/// It names the session and the occurrence by identifier and copies the schedule, which is all a
/// calendar needs to refuse an overlap. Only <see cref="TrainerCalendar"/> puts one in a calendar:
/// a caller can build a commitment, and has no way of adding it.
/// </remarks>
public sealed class CalendarCommitment : ValueObject
{
    /// <summary>
    /// The session the occurrence belongs to.
    /// </summary>
    public TrainingSessionId TrainingSessionId { get; private init; }

    /// <summary>
    /// The occurrence the trainer is committed to.
    /// </summary>
    public TrainingOccurrenceId TrainingOccurrenceId { get; private init; }

    /// <summary>
    /// When the occurrence takes place.
    /// </summary>
    public OccurrenceSchedule Schedule { get; private init; }

    private CalendarCommitment(
        TrainingSessionId trainingSessionId,
        TrainingOccurrenceId trainingOccurrenceId,
        OccurrenceSchedule schedule)
    {
        TrainingSessionId = trainingSessionId;
        TrainingOccurrenceId = trainingOccurrenceId;
        Schedule = schedule;
    }

    /// <summary>
    /// Builds a <see cref="CalendarCommitment"/> from parts that are already valid.
    /// </summary>
    /// <remarks>
    /// Whether the slot is free is the calendar's rule, not this value's: a commitment alone has
    /// nothing to refuse today, and answers a result like every other value object.
    /// </remarks>
    /// <param name="trainingSessionId">The session the occurrence belongs to.</param>
    /// <param name="trainingOccurrenceId">The occurrence.</param>
    /// <param name="schedule">When it takes place.</param>
    /// <returns>The commitment.</returns>
    public static Result<CalendarCommitment> Create(
        TrainingSessionId trainingSessionId,
        TrainingOccurrenceId trainingOccurrenceId,
        OccurrenceSchedule schedule)
    {
        ArgumentNullException.ThrowIfNull(trainingSessionId);
        ArgumentNullException.ThrowIfNull(trainingOccurrenceId);
        ArgumentNullException.ThrowIfNull(schedule);

        return Result<CalendarCommitment>.Success(
            new CalendarCommitment(trainingSessionId, trainingOccurrenceId, schedule));
    }

    /// <summary>
    /// Yields the parts this value is compared by.
    /// </summary>
    protected override IEnumerable<object?> GetEqualityComponents()
    {
        yield return TrainingSessionId;
        yield return TrainingOccurrenceId;
        yield return Schedule;
    }
}
