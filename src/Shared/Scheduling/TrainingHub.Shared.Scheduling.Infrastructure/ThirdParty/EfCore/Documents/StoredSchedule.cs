using TrainingHub.Shared.Infrastructure.ThirdParty.EfCore.Configurations;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.TrainingSessionAggregate.ValueObjects;

namespace TrainingHub.Shared.Scheduling.Infrastructure.ThirdParty.EfCore.Documents;

/// <summary>
/// The storage shape of an <see cref="OccurrenceSchedule"/> inside a document.
/// </summary>
/// <param name="StartsAt">When the occurrence starts.</param>
/// <param name="EndsAt">When it ends.</param>
internal sealed record StoredSchedule(DateTimeOffset StartsAt, DateTimeOffset EndsAt)
{
    /// <summary>
    /// Takes the storage shape of a schedule.
    /// </summary>
    public static StoredSchedule From(OccurrenceSchedule schedule) => new(schedule.StartsAt, schedule.EndsAt);

    /// <summary>
    /// Rebuilds the schedule through its factory, or fails the read naming the column.
    /// </summary>
    public OccurrenceSchedule ToSchedule(string column)
        => StoredValue.Read(OccurrenceSchedule.Create(StartsAt, EndsAt), column);
}
