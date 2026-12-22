using AwesomeAssertions;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.TrainingSessionAggregate;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.TrainingSessionAggregate.ValueObjects;
using TrainingHub.Shared.Scheduling.Domain.Tests.Helpers;
using Xunit;

namespace TrainingHub.Shared.Scheduling.Domain.Tests.Aggregates.TrainingSessionAggregate;

/// <summary>A room is independent of every other room in its building.</summary>
public sealed class RoomCodeTests
{
    /// <summary>Spelling differences cannot create an extra room.</summary>
    [Fact]
    public void NormalizationPreservesOneIdentity()
    {
        var room = RoomCode.Create(" brU-3 ").ShouldBeSuccess();
        room.Value.Should().Be("BRU-3");
        room.Should().Be(RoomCode.Create("BRU-3").ShouldBeSuccess());
        RoomCode.Create(new string('A', 40)).ShouldBeSuccess();
        RoomCode.Create(new string('A', 41)).ShouldContainError(TrainingSessionErrorCodes.InvalidRoomCode);
    }

    /// <summary>Omit the field for an unmanaged room.</summary>
    [Theory]
    [InlineData("  ")]
    [InlineData("A 1")]
    [InlineData("A/1")]
    [InlineData("É")]
    public void InvalidCodesAreRefused(string code)
        => RoomCode.Create(code).ShouldContainError(TrainingSessionErrorCodes.InvalidRoomCode);

    /// <summary>Compare every date, with no setup interval between classes.</summary>
    [Fact]
    public void AdjacentDatesFitButOneOverlapRefusesTheSelection()
    {
        var first = Moments.ScheduleIn(30);
        var second = Moments.ScheduleIn(31);
        RoomCode.CheckAvailability([first, second], [Moments.ScheduleIn(31, -3), Moments.ScheduleIn(31, 3)])
            .ShouldBeSuccess();
        RoomCode.CheckAvailability([first, second], [Moments.ScheduleIn(31, 2)])
            .ShouldContainError(TrainingSessionErrorCodes.RoomUnavailable);
    }
}
