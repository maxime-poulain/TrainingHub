using TrainingHub.Shared.Infrastructure.ThirdParty.EfCore.Configurations;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.TrainerCalendarAggregate;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.TrainerCalendarAggregate.ValueObjects;

namespace TrainingHub.Shared.Scheduling.Infrastructure.ThirdParty.EfCore.Documents;

/// <summary>Private intervals share the calendar's version with all commitments.</summary>
internal static class UnavailabilitiesDocument
{
    private const string Column = "Unavailabilities";

    public static string Write(List<Unavailability> intervals)
        => StoredDocument.Write(intervals.ConvertAll(interval =>
            new StoredUnavailability(interval.Id.Value, interval.StartsAt, interval.EndsAt)));

    public static List<Unavailability> Read(string json)
        => StoredDocument.Read<List<StoredUnavailability>>(json, Column).ConvertAll(interval =>
            StoredValue.Read(Unavailability.Create(
                UnavailabilityId.Create(interval.Id), interval.StartsAt, interval.EndsAt), Column));

    private sealed record StoredUnavailability(Guid Id, DateTimeOffset StartsAt, DateTimeOffset EndsAt);
}
