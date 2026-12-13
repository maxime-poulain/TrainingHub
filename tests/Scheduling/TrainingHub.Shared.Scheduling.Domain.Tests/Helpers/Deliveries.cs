using TrainingHub.Shared.Scheduling.Domain.Aggregates.TrainingSessionAggregate.ValueObjects;

namespace TrainingHub.Shared.Scheduling.Domain.Tests.Helpers;

/// <summary>
/// Delivery configurations the tests share.
/// </summary>
public static class Deliveries
{
    /// <summary>
    /// A place in Brussels.
    /// </summary>
    public static TrainingLocation Location(string street = "Rue de la Loi 16")
        => TrainingLocation.Create(PostalAddress.Create(street, "1000", "Brussels").ShouldBeSuccess()).ShouldBeSuccess();

    /// <summary>
    /// A remote room.
    /// </summary>
    public static RemoteAccess RemoteRoom(string url = "https://meet.example.com/room-1")
        => RemoteAccess.Create(url).ShouldBeSuccess();

    /// <summary>
    /// A capacity of a number of seats.
    /// </summary>
    public static Capacity Seats(int seats) => Capacity.Create(seats).ShouldBeSuccess();

    /// <summary>
    /// An on-site configuration.
    /// </summary>
    public static DeliveryConfiguration Onsite(int seats = 10)
        => DeliveryConfiguration.Create(DeliveryMode.Onsite, Location(), Seats(seats)).ShouldBeSuccess();

    /// <summary>
    /// A remote configuration.
    /// </summary>
    public static DeliveryConfiguration Remote(int seats = 10)
        => DeliveryConfiguration.Create(DeliveryMode.Remote, remoteAccess: RemoteRoom(), remoteCapacity: Seats(seats))
            .ShouldBeSuccess();

    /// <summary>
    /// A hybrid configuration.
    /// </summary>
    public static DeliveryConfiguration Hybrid(int onsiteSeats = 10, int remoteSeats = 10)
        => DeliveryConfiguration.Create(DeliveryMode.Hybrid, Location(), Seats(onsiteSeats), RemoteRoom(), Seats(remoteSeats))
            .ShouldBeSuccess();
}
