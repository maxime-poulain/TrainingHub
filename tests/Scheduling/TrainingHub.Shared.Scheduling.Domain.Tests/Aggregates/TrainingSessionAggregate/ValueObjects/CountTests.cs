using AwesomeAssertions;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.TrainingSessionAggregate;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.TrainingSessionAggregate.ValueObjects;
using TrainingHub.Shared.Scheduling.Domain.Tests.Helpers;
using Xunit;

namespace TrainingHub.Shared.Scheduling.Domain.Tests.Aggregates.TrainingSessionAggregate.ValueObjects;

/// <summary>
/// Behavior covered for the two value objects that count people: <c>Capacity</c> and
/// <c>MinimumParticipants</c>.
/// </summary>
public sealed class CountTests
{
    /// <summary>
    /// Capacity, at least one seat, returns success.
    /// </summary>
    [Theory]
    [InlineData(1)]
    [InlineData(250)]
    public void Capacity_AtLeastOneSeat_ReturnsSuccess(int seats)
    {
        Capacity.Create(seats).ShouldBeSuccess().Seats.Should().Be(seats);
    }

    /// <summary>
    /// Capacity, no seat or fewer, is refused.
    /// </summary>
    [Theory]
    [InlineData(0)]
    [InlineData(-3)]
    public void Capacity_NoSeatOrFewer_IsRefused(int seats)
    {
        Capacity.Create(seats).ShouldContainError(TrainingSessionErrorCodes.InvalidCapacity);
    }

    /// <summary>
    /// Minimum participants, at least one, returns success.
    /// </summary>
    [Fact]
    public void MinimumParticipants_AtLeastOne_ReturnsSuccess()
    {
        MinimumParticipants.Create(4).ShouldBeSuccess().Count.Should().Be(4);
    }

    /// <summary>
    /// Minimum participants, zero or fewer, is refused.
    /// </summary>
    [Theory]
    [InlineData(0)]
    [InlineData(-1)]
    public void MinimumParticipants_ZeroOrFewer_IsRefused(int count)
    {
        MinimumParticipants.Create(count).ShouldContainError(TrainingSessionErrorCodes.InvalidMinimumParticipants);
    }
}
