using AwesomeAssertions;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.RoomClosureAggregate;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.RoomClosureAggregate.DomainEvents;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.RoomClosureAggregate.ValueObjects;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.TrainingSessionAggregate.ValueObjects;
using TrainingHub.Shared.Scheduling.Domain.Tests.Helpers;
using Xunit;

namespace TrainingHub.Shared.Scheduling.Domain.Tests.Aggregates.RoomClosureAggregate;

/// <summary>SES-30, SES-31, SES-33. The days a room is closed, who may still book it, and its reopening (ADR 0205).</summary>
public sealed class RoomClosureTests
{
    private static readonly DateOnly FirstDay = new(2027, 3, 27);
    private static readonly DateOnly LastDay = new(2027, 3, 28);
    private static readonly UserId Author = UserId.Generate();

    /// <summary>A closure records who closed which rooms, when and why, and says so once.</summary>
    [Fact]
    public void Declare_RecordsItsAuthorAndAnnouncesTheRooms()
    {
        var closure = Closed();

        closure.Rooms.Codes.Select(room => room.Value).Should().Equal("A-1", "B-1");
        closure.Reason.Value.Should().Be("New ventilation.");
        closure.DeclaredBy.Should().Be(Author);
        closure.DeclaredAt.Should().Be(Moments.Now);
        closure.LiftedAt.Should().BeNull();
        closure.DomainEvents.Should().ContainSingle().Which.Should().BeOfType<RoomClosureDeclaredDomainEvent>()
            .Which.Should().BeEquivalentTo(new { RoomClosureId = closure.Id, closure.Rooms, closure.Period });
    }

    /// <summary>A closure under way can still be recorded. One whose last day has passed changes nothing.</summary>
    [Theory]
    [InlineData(-1, true)]
    [InlineData(0, false)]
    [InlineData(1, false)]
    public void Declare_EndsWithTheLastDay(int ticks, bool accepted)
    {
        var result = RoomClosure.Declare(RoomClosureId.Generate(), Rooms("A-1"), Period(), Reason(), Author, Period().EndsAt.AddTicks(ticks));

        if (accepted)
        {
            result.ShouldBeSuccess();
        }
        else
        {
            result.ShouldContainError(RoomClosureErrorCodes.AlreadyOver);
        }
    }

    /// <summary>Both days are closed whole in Brussels, the night the clocks change included.</summary>
    [Fact]
    public void Period_CoversWholeDaysInBrussels()
    {
        var period = Period();

        period.StartsAt.Should().Be(new DateTimeOffset(2027, 3, 26, 23, 0, 0, TimeSpan.Zero));
        period.EndsAt.Should().Be(new DateTimeOffset(2027, 3, 28, 22, 0, 0, TimeSpan.Zero));
        period.FirstDay.Should().Be(FirstDay);
        period.LastDay.Should().Be(LastDay);
        period.Should().Be(Period());
    }

    /// <summary>One day is a period. A last day before the first is not.</summary>
    [Fact]
    public void Period_EndsOnItsFirstDayOrLater()
    {
        ClosurePeriod.Create(FirstDay, FirstDay).ShouldBeSuccess().LastDay.Should().Be(FirstDay);
        ClosurePeriod.Create(FirstDay, FirstDay.AddDays(-1)).ShouldContainError(RoomClosureErrorCodes.InvalidPeriod);
        ClosurePeriod.Create(FirstDay, DateOnly.MaxValue).ShouldContainError(RoomClosureErrorCodes.InvalidPeriod);
        ClosurePeriod.Create(DateOnly.MinValue, FirstDay).ShouldContainError(RoomClosureErrorCodes.InvalidPeriod);
    }

    /// <summary>A selection with one class in a closure is refused whole. A class on the days around it is not.</summary>
    [Fact]
    public void CheckOpen_RefusesTheSelection_WhenOneClassIsInAClosure()
    {
        var day = DateOnly.FromDateTime(Moments.ScheduleIn(30).StartsAt.Date);
        var closed = ClosurePeriod.Create(day, day).ShouldBeSuccess();

        ClosurePeriod.CheckOpen([Moments.ScheduleIn(29), Moments.ScheduleIn(31)], [closed]).ShouldBeSuccess();
        ClosurePeriod.CheckOpen([Moments.ScheduleIn(29), Moments.ScheduleIn(30)], [closed]).ShouldContainError(RoomClosureErrorCodes.RoomClosed);
        ClosurePeriod.CheckOpen([Moments.ScheduleIn(30)], []).ShouldBeSuccess();
    }

    /// <summary>Each room counts once, whatever order they are written in, and between 1 and 50 are named.</summary>
    [Fact]
    public void Rooms_AreKeptOnce_InOneOrder()
    {
        Rooms("B-1", "a-1", "A-1").Should().Be(Rooms("A-1", "B-1"));
        ClosedRooms.Create([]).ShouldContainError(RoomClosureErrorCodes.InvalidRooms);
        Rooms([.. Enumerable.Range(1, 50).Select(number => $"R-{number}")]).Codes.Should().HaveCount(50);
        ClosedRooms.Create(Enumerable.Range(1, 51).Select(number => RoomCode.Create($"R-{number}").ShouldBeSuccess()))
            .ShouldContainError(RoomClosureErrorCodes.InvalidRooms);
    }

    /// <summary>A reason says something, in at most 500 characters.</summary>
    [Fact]
    public void Reason_HasBounds()
    {
        ClosureReason.Create($" {new string('a', 500)} ").ShouldBeSuccess().Value.Should().HaveLength(500);
        ClosureReason.Create(new string('a', 501)).ShouldContainError(RoomClosureErrorCodes.InvalidReason);
        ClosureReason.Create("  ").ShouldContainError(RoomClosureErrorCodes.InvalidReason);
        ClosureReason.Create(null!).ShouldContainError(RoomClosureErrorCodes.InvalidReason);
        Reason().Should().Be(Reason());
    }

    /// <summary>A closure is lifted once, until its last day ends, and a refusal changes nothing.</summary>
    [Fact]
    public void Lift_HappensOnce_BeforeTheLastDayEnds()
    {
        var closure = Closed();
        var lifter = UserId.Generate();
        closure.Lift(lifter, closure.Period.EndsAt).ShouldContainError(RoomClosureErrorCodes.AlreadyOver);
        closure.LiftedAt.Should().BeNull();
        closure.LiftedBy.Should().BeNull();

        var last = closure.Period.EndsAt.AddTicks(-1);
        closure.Lift(lifter, last).ShouldBeSuccess();
        closure.Lift(UserId.Generate(), last).ShouldContainError(RoomClosureErrorCodes.AlreadyLifted);

        closure.LiftedBy.Should().Be(lifter);
        closure.LiftedAt.Should().Be(last);
    }

    private static RoomClosure Closed()
        => RoomClosure.Declare(RoomClosureId.Generate(), Rooms("B-1", "A-1"), Period(), Reason(), Author, Moments.Now).ShouldBeSuccess();

    private static ClosurePeriod Period() => ClosurePeriod.Create(FirstDay, LastDay).ShouldBeSuccess();

    private static ClosureReason Reason() => ClosureReason.Create(" New ventilation. ").ShouldBeSuccess();

    private static ClosedRooms Rooms(params string[] codes)
        => ClosedRooms.Create(codes.Select(code => RoomCode.Create(code).ShouldBeSuccess())).ShouldBeSuccess();
}
