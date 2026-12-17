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
        delivery.OnsiteCapacity!.Seats.Should().Be(12);
        delivery.Offers(DeliveryChoice.Onsite).Should().BeTrue();
        delivery.Offers(DeliveryChoice.Remote).Should().BeFalse();
        delivery.CanSeat(12).Should().BeTrue();
        delivery.CanSeat(13).Should().BeFalse("a session held in a room alone seats no more than the room");
    }

    /// <summary>
    /// Remote, carries a remote room and no capacity, and offers no seat in a room.
    /// </summary>
    [Fact]
    public void Remote_CarriesARemoteRoomAndNoCapacity_AndOffersNoSeatInARoom()
    {
        var delivery = Deliveries.Remote();

        delivery.Mode.Should().Be(DeliveryMode.Remote);
        delivery.Location.Should().BeNull();
        delivery.RemoteAccess.Should().NotBeNull();
        delivery.OnsiteCapacity.Should().BeNull();
        delivery.Offers(DeliveryChoice.Onsite).Should().BeFalse();
        delivery.Offers(DeliveryChoice.Remote).Should().BeTrue();
        delivery.CanSeat(10_000).Should().BeTrue("a remote room holds whoever joins it");
    }

    /// <summary>
    /// Hybrid, bounds the room alone, and seats whoever follows remotely.
    /// </summary>
    [Fact]
    public void Hybrid_BoundsTheRoomAlone_AndSeatsWhoeverFollowsRemotely()
    {
        var delivery = Deliveries.Hybrid(onsiteSeats: 8);

        delivery.Mode.Should().Be(DeliveryMode.Hybrid);
        delivery.OnsiteCapacity!.Seats.Should().Be(8);
        delivery.Offers(DeliveryChoice.Onsite).Should().BeTrue();
        delivery.Offers(DeliveryChoice.Remote).Should().BeTrue();
        delivery.CanSeat(10_000).Should().BeTrue("whoever finds the room full may follow remotely");
    }

    /// <summary>
    /// Create, a part the mode needs and does not get, is refused once per missing part.
    /// </summary>
    [Fact]
    public void Create_APartTheModeNeedsAndDoesNotGet_IsRefusedOncePerMissingPart()
    {
        var errors = DeliveryConfiguration.Create(DeliveryMode.Hybrid).ShouldBeFailure();

        errors.Should().HaveCount(3, "a place, the room's capacity and a remote room are missing")
            .And.OnlyContain(error => error.ErrorCode == TrainingSessionErrorCodes.InvalidDelivery);
    }

    /// <summary>
    /// Create, a part the mode has no use for, is refused rather than ignored.
    /// </summary>
    [Fact]
    public void Create_APartTheModeHasNoUseFor_IsRefusedRatherThanIgnored()
    {
        DeliveryConfiguration
            .Create(DeliveryMode.Remote, Deliveries.Location(), null, Deliveries.RemoteRoom())
            .ShouldContainError(TrainingSessionErrorCodes.InvalidDelivery);
        DeliveryConfiguration
            .Create(DeliveryMode.Onsite, Deliveries.Location(), Deliveries.Seats(8), Deliveries.RemoteRoom())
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
