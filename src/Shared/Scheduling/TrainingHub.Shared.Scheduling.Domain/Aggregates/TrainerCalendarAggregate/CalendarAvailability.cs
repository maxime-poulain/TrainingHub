using TrainingHub.Shared.Common.Results;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.TrainerCalendarAggregate.ValueObjects;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.TrainingSessionAggregate.ValueObjects;

namespace TrainingHub.Shared.Scheduling.Domain.Aggregates.TrainerCalendarAggregate;

/// <summary>The same availability check for preview, reservation and a change of time.</summary>
public static class CalendarAvailability
{
    /// <summary>Checks one proposed occurrence without changing any commitment.</summary>
    public static Result Check(
        IReadOnlyCollection<CalendarCommitment> commitments,
        IReadOnlyCollection<Unavailability> declarations,
        OccurrenceSchedule schedule,
        PostalAddress? address)
    {
        ArgumentNullException.ThrowIfNull(commitments);
        ArgumentNullException.ThrowIfNull(declarations);
        ArgumentNullException.ThrowIfNull(schedule);

        if (commitments.Any(commitment => commitment.Schedule.Overlaps(schedule)))
        {
            return Result.Failure(TrainerCalendarErrorCodes.Overlap,
                "The trainer is already committed to another occurrence during that time.");
        }

        if (declarations.Any(interval => interval.Overlaps(schedule)))
        {
            return Result.Failure(TrainerCalendarErrorCodes.Unavailable,
                "The trainer is unavailable during this occurrence.");
        }

        return CheckJourneys(commitments.Select(item => (item.Schedule, item.Address, false))
            .Append((schedule, address, true)).OrderBy(item => item.Item1.StartsAt), DateTimeOffset.MinValue);
    }

    internal static Result CheckJourneys(
        IEnumerable<(OccurrenceSchedule Schedule, PostalAddress? Address, bool Changed)> timeline,
        DateTimeOffset now)
    {
        PostalAddress? previousAddress = null;
        var lastEnd = DateTimeOffset.MinValue;
        var free = TimeSpan.Zero;
        var checkJourney = false;
        foreach (var (schedule, address, changed) in timeline)
        {
            if (previousAddress is not null)
            {
                free += schedule.StartsAt - lastEnd;
            }

            lastEnd = schedule.EndsAt;
            checkJourney |= changed;
            if (address is null)
            {
                // Both remote teaching and a draft awaiting delivery occupy time without
                // establishing a physical destination. Neither supplies time to travel.
                continue;
            }

            if (checkJourney && lastEnd > now && previousAddress is not null
                && previousAddress != address && free < TrainerCalendar.TravelTime)
            {
                return Result.Failure(TrainerCalendarErrorCodes.InsufficientTravelTime,
                    "Allow at least 60 minutes of free time to travel between locations.");
            }

            previousAddress = address;
            checkJourney = changed;
            free = TimeSpan.Zero;
        }

        return Result.Success();
    }
}
