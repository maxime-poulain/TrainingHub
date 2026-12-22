using TrainingHub.Shared.Infrastructure.ThirdParty.EfCore.Configurations;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.TrainingSessionAggregate.ValueObjects;

namespace TrainingHub.Shared.Scheduling.Infrastructure.ThirdParty.EfCore.Documents;

/// <summary>
/// The storage shape of a <see cref="TrainingLocation"/> inside a document: a session's own place,
/// or the one an occurrence was moved to.
/// </summary>
internal sealed record StoredLocation(
    string Street,
    string PostalCode,
    string City,
    string? VenueName,
    string? Instructions,
    string? RoomCode = null)
{
    /// <summary>
    /// Takes the storage shape of a place.
    /// </summary>
    public static StoredLocation From(TrainingLocation location) => new(
        location.Address.Street,
        location.Address.PostalCode,
        location.Address.City,
        location.VenueName?.Value,
        location.Instructions?.Value,
        location.RoomCode?.Value);

    /// <summary>
    /// Rebuilds the place through the domain's factories, each part read under the column's name.
    /// </summary>
    public TrainingLocation ToLocation(string column) => StoredValue.Read(TrainingLocation.Create(
        StoredValue.Read(PostalAddress.Create(Street, PostalCode, City), column),
        VenueName is null ? null : StoredValue.Read(Domain.Aggregates.TrainingSessionAggregate.ValueObjects.VenueName.Create(VenueName), column),
        Instructions is null ? null : StoredValue.Read(AccessInstructions.Create(Instructions), column),
        RoomCode is null ? null : StoredValue.Read(Domain.Aggregates.TrainingSessionAggregate.ValueObjects.RoomCode.Create(RoomCode), column)), column);
}
