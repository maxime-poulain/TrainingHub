using TrainingHub.Shared.Scheduling.Application.Dtos.TrainerCalendars;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.TrainerCalendarAggregate.ValueObjects;

namespace TrainingHub.Shared.Scheduling.Application.Projections;

/// <summary>The private calendar and its outstanding conflicts, derived from one version.</summary>
public static class TrainerCalendarProjections
{
    /// <summary>SQL Server never issues this version. Concurrent first writes contend for the trainer key.</summary>
    public static byte[] InitialVersion => new byte[8];

    /// <summary>The trainer's calendar before the first reservation or declaration.</summary>
    public static TrainerCalendarDto Empty => new([], [], InitialVersion);

    /// <summary>Report an occurrence once even when several declarations overlap it.</summary>
    public static TrainerCalendarDto From(
        IEnumerable<Unavailability> declarations,
        IEnumerable<CalendarCommitment> commitments,
        byte[] version,
        DateTimeOffset now)
    {
        var intervals = declarations
            .Where(interval => interval.EndsAt > now)
            .OrderBy(interval => interval.StartsAt)
            .ThenBy(interval => interval.Id.Value)
            .ToList();
        var conflicts = commitments
            .Where(item => item.Schedule.EndsAt > now && intervals.Exists(interval => interval.Overlaps(item.Schedule)))
            .OrderBy(item => item.Schedule.StartsAt)
            .Select(item => new CalendarConflictDto(
                item.TrainingSessionId.Value, item.TrainingOccurrenceId.Value, item.Schedule.StartsAt, item.Schedule.EndsAt))
            .ToList();

        return new TrainerCalendarDto(
            intervals.ConvertAll(interval => new UnavailabilityDto(interval.Id.Value, interval.StartsAt, interval.EndsAt)),
            conflicts,
            version);
    }
}
