using AwesomeAssertions;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.TrainingSessionAggregate;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.TrainingSessionAggregate.ValueObjects;
using TrainingHub.Shared.Scheduling.Domain.Tests.Helpers;
using Xunit;

namespace TrainingHub.Shared.Scheduling.Domain.Tests.Aggregates.TrainingSessionAggregate.ValueObjects;

/// <summary>
/// Behavior covered for <c>OccurrenceSchedule</c>.
/// </summary>
public sealed class OccurrenceScheduleTests
{
    private static readonly DateTimeOffset Nine = new(2027, 4, 12, 9, 0, 0, TimeSpan.Zero);

    /// <summary>
    /// Create, an end after the start, returns the schedule and its duration.
    /// </summary>
    [Fact]
    public void Create_AnEndAfterTheStart_ReturnsTheScheduleAndItsDuration()
    {
        var schedule = OccurrenceSchedule.Create(Nine, Nine.AddHours(3)).ShouldBeSuccess();

        schedule.StartsAt.Should().Be(Nine);
        schedule.EndsAt.Should().Be(Nine.AddHours(3));
        schedule.Duration.Should().Be(TimeSpan.FromHours(3));
    }

    /// <summary>
    /// Create, an end at or before the start, is refused.
    /// </summary>
    [Theory]
    [InlineData(0)]
    [InlineData(-1)]
    public void Create_AnEndAtOrBeforeTheStart_IsRefused(int minutesAfterTheStart)
    {
        OccurrenceSchedule.Create(Nine, Nine.AddMinutes(minutesAfterTheStart))
            .ShouldContainError(TrainingSessionErrorCodes.OccurrenceEndsBeforeItStarts);
    }

    /// <summary>
    /// Create, the same instants written with another offset, is the same schedule kept in UTC.
    /// </summary>
    [Fact]
    public void Create_TheSameInstantsWrittenWithAnotherOffset_IsTheSameScheduleKeptInUtc()
    {
        var written = Nine.ToOffset(TimeSpan.FromHours(2));

        var schedule = OccurrenceSchedule.Create(written, written.AddHours(3)).ShouldBeSuccess();

        schedule.Should().Be(OccurrenceSchedule.Create(Nine, Nine.AddHours(3)).ShouldBeSuccess());
        schedule.StartsAt.Offset.Should().Be(TimeSpan.Zero);
    }

    /// <summary>
    /// Create in Brussels time, a winter day and a summer day, applies the offset of that day.
    /// </summary>
    [Theory]
    [InlineData(1, 8)]
    [InlineData(7, 7)]
    public void CreateInBrusselsTime_AWinterDayAndASummerDay_AppliesTheOffsetOfThatDay(int month, int expectedUtcHour)
    {
        var schedule = OccurrenceSchedule
            .CreateInBrusselsTime(new DateOnly(2027, month, 15), new TimeOnly(9, 0), new TimeOnly(12, 30))
            .ShouldBeSuccess();

        schedule.StartsAt.Should().Be(new DateTimeOffset(2027, month, 15, expectedUtcHour, 0, 0, TimeSpan.Zero));
        schedule.Duration.Should().Be(TimeSpan.FromHours(3.5));
    }

    /// <summary>
    /// Create in Brussels time, the hour the clocks skip in spring, is refused.
    /// </summary>
    [Fact]
    public void CreateInBrusselsTime_TheHourTheClocksSkipInSpring_IsRefused()
    {
        OccurrenceSchedule
            .CreateInBrusselsTime(new DateOnly(2027, 3, 28), new TimeOnly(2, 30), new TimeOnly(5, 0))
            .ShouldContainError(TrainingSessionErrorCodes.LocalTimeDoesNotExist);
    }

    /// <summary>
    /// Create in Brussels time, the hour the clocks repeat in autumn, is refused.
    /// </summary>
    [Fact]
    public void CreateInBrusselsTime_TheHourTheClocksRepeatInAutumn_IsRefused()
    {
        OccurrenceSchedule
            .CreateInBrusselsTime(new DateOnly(2027, 10, 31), new TimeOnly(1, 0), new TimeOnly(2, 30))
            .ShouldContainError(TrainingSessionErrorCodes.LocalTimeIsAmbiguous);
    }

    /// <summary>
    /// Create in Brussels time, an end before the start, is refused rather than read as past midnight.
    /// </summary>
    [Fact]
    public void CreateInBrusselsTime_AnEndBeforeTheStart_IsRefusedRatherThanReadAsPastMidnight()
    {
        OccurrenceSchedule
            .CreateInBrusselsTime(new DateOnly(2027, 4, 12), new TimeOnly(22, 0), new TimeOnly(1, 0))
            .ShouldContainError(TrainingSessionErrorCodes.OccurrenceEndsBeforeItStarts);
    }

    /// <summary>
    /// Overlaps, schedules sharing time, is true in both directions.
    /// </summary>
    [Fact]
    public void Overlaps_SchedulesSharingTime_IsTrueInBothDirections()
    {
        var morning = OccurrenceSchedule.Create(Nine, Nine.AddHours(3)).ShouldBeSuccess();
        var lateMorning = OccurrenceSchedule.Create(Nine.AddHours(2), Nine.AddHours(5)).ShouldBeSuccess();

        morning.Overlaps(lateMorning).Should().BeTrue();
        lateMorning.Overlaps(morning).Should().BeTrue();
    }

    /// <summary>
    /// Overlaps, one schedule ending as the other starts, is false.
    /// </summary>
    [Fact]
    public void Overlaps_OneScheduleEndingAsTheOtherStarts_IsFalse()
    {
        var morning = OccurrenceSchedule.Create(Nine, Nine.AddHours(3)).ShouldBeSuccess();
        var afternoon = OccurrenceSchedule.Create(Nine.AddHours(3), Nine.AddHours(6)).ShouldBeSuccess();

        morning.Overlaps(afternoon).Should().BeFalse();
        afternoon.Overlaps(morning).Should().BeFalse();
    }
}
