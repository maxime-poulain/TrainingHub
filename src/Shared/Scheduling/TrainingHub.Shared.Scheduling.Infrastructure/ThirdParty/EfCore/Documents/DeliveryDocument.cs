using TrainingHub.Shared.Common.Results;
using TrainingHub.Shared.Infrastructure.ThirdParty.EfCore.Configurations;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.TrainingSessionAggregate.ValueObjects;

namespace TrainingHub.Shared.Scheduling.Infrastructure.ThirdParty.EfCore.Documents;

/// <summary>
/// The <c>Delivery</c> column: a <see cref="DeliveryConfiguration"/> written as one JSON document
/// and rebuilt through the domain's factories.
/// </summary>
/// <remarks>
/// <para>
/// A delivery configuration is made of value objects, some of them made of value objects in their
/// turn, and its factory holds the rule that says which parts a mode needs and which it refuses.
/// EF Core builds a complex type through a constructor of scalars, which this type does not have
/// and will not be given. So the column holds a document of plain parts, and reading it goes back
/// through every factory: a stored delivery the domain would refuse today fails the read and names
/// the column (ADR 0115).
/// </para>
/// <para>
/// A document written while a remote room had a capacity still carries it; the reader leaves that
/// part aside, since only the room has a capacity now (ADR 0141).
/// </para>
/// </remarks>
internal static class DeliveryDocument
{
    private const string Column = "Delivery";

    /// <summary>
    /// Writes a delivery configuration as the document its column holds.
    /// </summary>
    public static string Write(DeliveryConfiguration delivery)
        => StoredDocument.Write(new StoredDelivery(
            delivery.Mode.Name,
            delivery.Location is { } location
                ? new StoredLocation(
                    location.Address.Street,
                    location.Address.PostalCode,
                    location.Address.City,
                    location.VenueName?.Value,
                    location.Instructions?.Value,
                    location.RoomCode?.Value)
                : null,
            delivery.OnsiteCapacity?.Seats,
            delivery.RemoteAccess is { } remoteAccess
                ? new StoredRemoteAccess(remoteAccess.Url.OriginalString, remoteAccess.Instructions?.Value)
                : null));

    /// <summary>
    /// Rebuilds a delivery configuration from its document, through the domain's factories.
    /// </summary>
    public static DeliveryConfiguration Read(string json)
    {
        var stored = StoredDocument.Read<StoredDelivery>(json, Column);

        return Rebuilt(DeliveryConfiguration.Create(
            DeliveryMode.FromName(stored.Mode),
            stored.Location is { } location ? Location(location) : null,
            stored.OnsiteCapacity is { } onsiteSeats ? Rebuilt(Capacity.Create(onsiteSeats)) : null,
            stored.RemoteAccess is { } remoteAccess ? RemoteRoom(remoteAccess) : null));
    }

    private static TrainingLocation Location(StoredLocation stored)
        => Rebuilt(TrainingLocation.Create(
            Rebuilt(PostalAddress.Create(stored.Street, stored.PostalCode, stored.City)),
            stored.VenueName is { } venueName ? Rebuilt(VenueName.Create(venueName)) : null,
            Instructions(stored.Instructions),
            stored.RoomCode is { } code ? Rebuilt(RoomCode.Create(code)) : null));

    private static RemoteAccess RemoteRoom(StoredRemoteAccess stored)
        => Rebuilt(RemoteAccess.Create(stored.Url, Instructions(stored.Instructions)));

    private static AccessInstructions? Instructions(string? stored)
        => stored is null ? null : Rebuilt(AccessInstructions.Create(stored));

    private static TValue Rebuilt<TValue>(Result<TValue> rebuilt) => StoredValue.Read(rebuilt, Column);

    private sealed record StoredDelivery(
        string Mode,
        StoredLocation? Location,
        int? OnsiteCapacity,
        StoredRemoteAccess? RemoteAccess);

    private sealed record StoredLocation(
        string Street,
        string PostalCode,
        string City,
        string? VenueName,
        string? Instructions,
        string? RoomCode = null);

    private sealed record StoredRemoteAccess(string Url, string? Instructions);
}
