using TrainingHub.Shared.Common.Results;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.TrainerCalendarAggregate.ValueObjects;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.TrainingSessionAggregate;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.TrainingSessionAggregate.ValueObjects;

namespace TrainingHub.Shared.Scheduling.Domain.Aggregates.TrainerCalendarAggregate;

/// <summary>The same availability check for preview, reservation and a change of time.</summary>
public static class CalendarAvailability
{
    /// <summary>Checks an interval against the calendar, excluding the previous slot of an occurrence being moved.</summary>
    public static Result Check(
        IEnumerable<CalendarCommitment> commitments,
        OccurrenceSchedule schedule,
        TrainingOccurrenceId? moved = null)
    {
        ArgumentNullException.ThrowIfNull(commitments);
        ArgumentNullException.ThrowIfNull(schedule);

        return commitments.Any(commitment => commitment.TrainingOccurrenceId != moved && commitment.Schedule.Overlaps(schedule))
            ? Result.Failure(TrainerCalendarErrorCodes.Overlap,
                "The trainer is already committed to another occurrence during that time.")
            : Result.Success();
    }
}
