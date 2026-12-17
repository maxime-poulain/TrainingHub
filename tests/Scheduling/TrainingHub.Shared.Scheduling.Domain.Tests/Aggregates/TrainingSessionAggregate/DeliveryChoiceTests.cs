using AwesomeAssertions;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.TrainingSessionAggregate;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.TrainingSessionAggregate.ValueObjects;
using TrainingHub.Shared.Scheduling.Domain.Tests.Helpers;
using Xunit;

namespace TrainingHub.Shared.Scheduling.Domain.Tests.Aggregates.TrainingSessionAggregate;

/// <summary>
/// Behavior covered for reading a <c>DeliveryChoice</c> from a request and from a column.
/// </summary>
public sealed class DeliveryChoiceTests
{
    /// <summary>
    /// The two seats are read by their exact names; anything else is refused with its code.
    /// </summary>
    [Fact]
    public void Create_ReadsTheTwoSeats_AndRefusesAnythingElse()
    {
        DeliveryChoice.Create("Onsite").ShouldBeSuccess().Should().Be(DeliveryChoice.Onsite);
        DeliveryChoice.Create("Remote").ShouldBeSuccess().Should().Be(DeliveryChoice.Remote);
        DeliveryChoice.Create("Hybrid").ShouldContainError(TrainingSessionErrorCodes.UnknownSeat);
        DeliveryChoice.Create("onsite").ShouldContainError(TrainingSessionErrorCodes.UnknownSeat);
    }

    /// <summary>
    /// A stored name the domain does not know is a corrupted row, and throws.
    /// </summary>
    [Fact]
    public void FromName_AnUnknownStoredName_Throws()
    {
        DeliveryChoice.FromName("Remote").Should().Be(DeliveryChoice.Remote);
        ((Action)(() => DeliveryChoice.FromName("Balcony"))).Should().Throw<ArgumentOutOfRangeException>();
    }

    /// <summary>
    /// Each seat names the other one, the seat a participant changes to.
    /// </summary>
    [Fact]
    public void Other_IsTheOtherOfTheTwoSeats()
    {
        DeliveryChoice.Onsite.Other.Should().Be(DeliveryChoice.Remote);
        DeliveryChoice.Remote.Other.Should().Be(DeliveryChoice.Onsite);
    }
}
