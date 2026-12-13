using AwesomeAssertions;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.TrainingSessionAggregate;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.TrainingSessionAggregate.ValueObjects;
using TrainingHub.Shared.Scheduling.Domain.Tests.Helpers;
using Xunit;

namespace TrainingHub.Shared.Scheduling.Domain.Tests.Aggregates.TrainingSessionAggregate.ValueObjects;

/// <summary>
/// Behavior covered for <c>DeliveryConfiguration</c>.
/// </summary>
public sealed class DeliveryConfigurationTests
{
    /// <summary>
    /// Onsite, carries a place and its capacity, and offers no remote seat.
    /// </summary>
    [Fact]
    public void Onsite_CarriesAPlaceAndItsCapacity_AndOffersNoRemoteSeat()
    {
        var delivery = Deliveries.Onsite(seats: 12);

        delivery.Mode.Should().Be(DeliveryMode.Onsite);
        delivery.Location.Should().NotBeNull();
        delivery.RemoteAccess.Should().BeNull();
        delivery.CapacityFor(DeliveryChoice.Onsite)!.Seats.Should().Be(12);
        delivery.CapacityFor(DeliveryChoice.Remote).Should().BeNull();
        delivery.TotalSeats.Should().Be(12);
    }

    /// <summary>
    /// Remote, carries a remote room and its capacity, and offers no seat in a room.
    /// </summary>
    [Fact]
    public void Remote_CarriesARemoteRoomAndItsCapacity_AndOffersNoSeatInARoom()
    {
        var delivery = Deliveries.Remote(seats: 40);

        delivery.Mode.Should().Be(DeliveryMode.Remote);
        delivery.Location.Should().BeNull();
        delivery.RemoteAccess.Should().NotBeNull();
        delivery.CapacityFor(DeliveryChoice.Onsite).Should().BeNull();
        delivery.CapacityFor(DeliveryChoice.Remote)!.Seats.Should().Be(40);
        delivery.TotalSeats.Should().Be(40);
    }

    /// <summary>
    /// Hybrid, keeps two capacities, and adds them only to say how many the session seats.
    /// </summary>
    [Fact]
    public void Hybrid_KeepsTwoCapacities_AndAddsThemOnlyToSayHowManyTheSessionSeats()
    {
        var delivery = Deliveries.Hybrid(onsiteSeats: 8, remoteSeats: 20);

        delivery.Mode.Should().Be(DeliveryMode.Hybrid);
        delivery.CapacityFor(DeliveryChoice.Onsite)!.Seats.Should().Be(8);
        delivery.CapacityFor(DeliveryChoice.Remote)!.Seats.Should().Be(20);
        delivery.TotalSeats.Should().Be(28);
    }

    /// <summary>
    /// Create, a part the mode needs and does not get, is refused once per missing part.
    /// </summary>
    [Fact]
    public void Create_APartTheModeNeedsAndDoesNotGet_IsRefusedOncePerMissingPart()
    {
        var errors = DeliveryConfiguration.Create(DeliveryMode.Hybrid, Deliveries.Location(), Deliveries.Seats(8))
            .ShouldBeFailure();

        errors.Should().HaveCount(2)
            .And.OnlyContain(error => error.ErrorCode == TrainingSessionErrorCodes.InvalidDelivery);
    }

    /// <summary>
    /// Create, a part the mode has no use for, is refused rather than ignored.
    /// </summary>
    [Fact]
    public void Create_APartTheModeHasNoUseFor_IsRefusedRatherThanIgnored()
    {
        DeliveryConfiguration
            .Create(DeliveryMode.Remote, Deliveries.Location(), null, Deliveries.RemoteRoom(), Deliveries.Seats(8))
            .ShouldContainError(TrainingSessionErrorCodes.InvalidDelivery);
        DeliveryConfiguration
            .Create(DeliveryMode.Onsite, Deliveries.Location(), Deliveries.Seats(8), remoteCapacity: Deliveries.Seats(8))
            .ShouldContainError(TrainingSessionErrorCodes.InvalidDelivery);
    }

    /// <summary>
    /// Two configurations, built from equal parts, are equal.
    /// </summary>
    [Fact]
    public void TwoConfigurations_BuiltFromEqualParts_AreEqual()
    {
        Deliveries.Hybrid().Should().Be(Deliveries.Hybrid());
        Deliveries.Onsite(10).Should().NotBe(Deliveries.Onsite(11));
    }
}
