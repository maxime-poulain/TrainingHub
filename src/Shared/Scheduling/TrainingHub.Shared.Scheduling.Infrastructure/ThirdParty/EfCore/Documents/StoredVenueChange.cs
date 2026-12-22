using TrainingHub.Shared.Common.Results;
using TrainingHub.Shared.Infrastructure.ThirdParty.EfCore.Configurations;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.TrainingSessionAggregate.ValueObjects;

namespace TrainingHub.Shared.Scheduling.Infrastructure.ThirdParty.EfCore.Documents;

/// <summary>
/// The storage shape of a <see cref="VenueChange"/> inside a document: the places an occurrence was
/// moved to, whether the session still holds it or called it off.
/// </summary>
internal sealed record StoredVenueChange(
    StoredVenue PreviousVenue,
    StoredVenue NewVenue,
    string Reason,
    Guid ChangedBy,
    DateTimeOffset ChangedAt)
{
    /// <summary>
    /// Takes the storage shape of a change of venue.
    /// </summary>
    public static StoredVenueChange From(VenueChange change) => new(
        StoredVenue.From(change.PreviousVenue),
        StoredVenue.From(change.NewVenue),
        change.Reason.Value,
        change.ChangedBy.Value,
        change.ChangedAt);

    /// <summary>
    /// What the change's factory answers for these parts, each read under the column's name.
    /// </summary>
    public Result<VenueChange> ToVenueChange(string column) => VenueChange.Create(
        PreviousVenue.ToVenue(column),
        NewVenue.ToVenue(column),
        StoredValue.Read(VenueChangeReason.Create(Reason), column),
        UserId.Create(ChangedBy),
        ChangedAt);
}

/// <summary>
/// The storage shape of an <see cref="OccurrenceVenue"/>.
/// </summary>
internal sealed record StoredVenue(StoredLocation Location, int Capacity)
{
    /// <summary>
    /// Takes the storage shape of a venue.
    /// </summary>
    public static StoredVenue From(OccurrenceVenue venue) => new(StoredLocation.From(venue.Location), venue.Capacity.Seats);

    /// <summary>
    /// Rebuilds the venue through the domain's factories.
    /// </summary>
    public OccurrenceVenue ToVenue(string column) => StoredValue.Read(OccurrenceVenue.Create(
        Location.ToLocation(column),
        StoredValue.Read(Domain.Aggregates.TrainingSessionAggregate.ValueObjects.Capacity.Create(Capacity), column)), column);
}
