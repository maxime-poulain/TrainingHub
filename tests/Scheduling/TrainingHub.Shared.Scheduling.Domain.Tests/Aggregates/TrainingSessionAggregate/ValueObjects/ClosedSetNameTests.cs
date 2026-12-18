using AwesomeAssertions;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.TrainingSessionAggregate;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.TrainingSessionAggregate.ValueObjects;
using TrainingHub.Shared.Scheduling.Domain.Tests.Helpers;
using Xunit;

namespace TrainingHub.Shared.Scheduling.Domain.Tests.Aggregates.TrainingSessionAggregate.ValueObjects;

/// <summary>
/// The three closed sets a session is stored with, resolved back from the name each was written as.
/// </summary>
public sealed class ClosedSetNameTests
{
    /// <summary>Every status is found again under its own name.</summary>
    [Fact]
    public void EveryStatus_IsResolvedFromItsName()
    {
        TrainingSessionStatus[] all =
            [
                TrainingSessionStatus.Draft, TrainingSessionStatus.Published, TrainingSessionStatus.Canceled,
                TrainingSessionStatus.Completed, TrainingSessionStatus.Discarded,
            ];

        all.Select(status => TrainingSessionStatus.FromName(status.Name)).Should().Equal(all);
    }

    /// <summary>Every delivery mode is found again under its own name.</summary>
    [Fact]
    public void EveryDeliveryMode_IsResolvedFromItsName()
    {
        DeliveryMode[] all = [DeliveryMode.Onsite, DeliveryMode.Remote, DeliveryMode.Hybrid];

        all.Select(mode => DeliveryMode.FromName(mode.Name)).Should().Equal(all);
    }

    /// <summary>Every reschedule reason is found again under its own name.</summary>
    [Fact]
    public void EveryRescheduleReason_IsResolvedFromItsName()
    {
        RescheduleReason[] all = [RescheduleReason.Planned, RescheduleReason.Unforeseen];

        all.Select(reason => RescheduleReason.FromName(reason.Name)).Should().Equal(all);
    }

    /// <summary>
    /// A name no member answers to is a row changed outside the application, and is thrown rather
    /// than answered: exact spelling, exact case.
    /// </summary>
    /// <param name="name">A name no member of any of the three sets carries.</param>
    [Theory]
    [InlineData("")]
    [InlineData("Postponed")]
    [InlineData("draft")]
    [InlineData("onsite")]
    [InlineData("planned")]
    public void ANameNoMemberCarries_IsThrown(string name)
    {
        var status = () => TrainingSessionStatus.FromName(name);
        var mode = () => DeliveryMode.FromName(name);
        var reason = () => RescheduleReason.FromName(name);

        status.Should().Throw<ArgumentOutOfRangeException>();
        mode.Should().Throw<ArgumentOutOfRangeException>();
        reason.Should().Throw<ArgumentOutOfRangeException>();
    }

    /// <summary>Every delivery mode a caller asks for by its exact name is found.</summary>
    [Fact]
    public void EveryDeliveryMode_IsCreatedFromItsName()
    {
        DeliveryMode[] all = [DeliveryMode.Onsite, DeliveryMode.Remote, DeliveryMode.Hybrid];

        all.Select(mode => DeliveryMode.Create(mode.Name).ShouldBeSuccess()).Should().Equal(all);
    }

    /// <summary>
    /// A delivery mode a caller asks for by a name no mode carries is refused, not thrown: the
    /// name came from a request, and the caller is told.
    /// </summary>
    /// <param name="name">A name no delivery mode carries.</param>
    [Theory]
    [InlineData("")]
    [InlineData("onsite")]
    [InlineData("Online")]
    public void ADeliveryMode_AskedForByANameNoModeCarries_IsRefused(string name)
    {
        DeliveryMode.Create(name).ShouldContainError(TrainingSessionErrorCodes.UnknownDeliveryMode);
    }
}
