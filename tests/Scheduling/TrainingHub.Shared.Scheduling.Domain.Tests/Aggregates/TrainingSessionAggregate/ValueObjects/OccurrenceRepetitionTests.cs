using AwesomeAssertions;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.TrainingSessionAggregate;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.TrainingSessionAggregate.ValueObjects;
using TrainingHub.Shared.Scheduling.Domain.Tests.Helpers;
using Xunit;

namespace TrainingHub.Shared.Scheduling.Domain.Tests.Aggregates.TrainingSessionAggregate.ValueObjects;

/// <summary>The dates and times the trainer can review before confirming.</summary>
public sealed class OccurrenceRepetitionTests
{
    private static readonly TimeOnly Evening = new(21, 0);

    /// <summary>A Saturday ends at midnight. Neither Sunday nor Easter Monday consumes the count.</summary>
    [Fact]
    public void Consecutive_CountsOnlyEligibleDays()
    {
        var saturday = new DateOnly(2027, 3, 27);
        var repetition = OccurrenceRepetition.Create(saturday, Evening, TimeOnly.MinValue, 3, "Consecutive")
            .ShouldBeSuccess();

        repetition.Occurrences.Select(item => item.Day).Should().Equal(saturday, saturday.AddDays(3), saturday.AddDays(4));
        repetition.Occurrences.Select(item => item.Schedule.Duration).Should().OnlyContain(time => time == TimeSpan.FromHours(3));
        repetition.Occurrences[0].Schedule.EndsAt.Should().Be(new DateTimeOffset(2027, 3, 27, 23, 0, 0, TimeSpan.Zero));
    }

    /// <summary>Ascension and Armistice Day are skipped by a full week, preserving Thursday.</summary>
    [Theory]
    [InlineData(4, 29)]
    [InlineData(11, 4)]
    public void Weekly_PreservesTheWeekdayAcrossAHoliday(int month, int day)
    {
        var thursday = new DateOnly(2027, month, day);
        var repetition = OccurrenceRepetition.Create(thursday, Evening, TimeOnly.MinValue, 3, "Weekly").ShouldBeSuccess();

        repetition.Occurrences.Select(item => item.Day).Should().Equal(thursday, thursday.AddDays(14), thursday.AddDays(21));
    }

    /// <summary>All ten statutory holidays are skipped even when they are the first requested date.</summary>
    [Theory]
    [InlineData(2027, 1, 1)]
    [InlineData(2027, 3, 29)]
    [InlineData(2027, 5, 1)]
    [InlineData(2027, 5, 6)]
    [InlineData(2027, 5, 17)]
    [InlineData(2027, 7, 21)]
    [InlineData(2028, 8, 15)]
    [InlineData(2027, 11, 1)]
    [InlineData(2027, 11, 11)]
    [InlineData(2027, 12, 25)]
    public void Weekly_SkipsAHolidayAtTheStart(int year, int month, int day)
    {
        var date = new DateOnly(year, month, day);
        var repetition = OccurrenceRepetition.Create(date, Evening, TimeOnly.MinValue, 1, "Weekly").ShouldBeSuccess();

        // Christmas is followed by New Year's Day on the same weekday.
        repetition.Occurrences.Single().Day.Should().Be(date.AddDays(month == 12 ? 14 : 7));
    }

    /// <summary>Each Thursday is resolved independently on both sides of each Brussels clock change.</summary>
    [Theory]
    [InlineData(3, 25, 20, 19)]
    [InlineData(10, 28, 19, 20)]
    public void Weekly_KeepsBothBrusselsTimes(int month, int day, int firstHour, int secondHour)
    {
        var repetition = OccurrenceRepetition.Create(new DateOnly(2027, month, day), Evening, TimeOnly.MinValue, 2, "Weekly")
            .ShouldBeSuccess();

        repetition.Occurrences.Select(item => item.Schedule.StartsAt.Hour).Should().Equal(firstHour, secondHour);
        repetition.Occurrences.Select(item => item.Schedule.EndsAt.Hour).Should().Equal(firstHour + 3, secondHour + 3);
    }

    /// <summary>Impossible repetitions and invalid input fail without searching an unbounded calendar.</summary>
    [Theory]
    [InlineData(7, 1, "Weekly")]
    [InlineData(8, 0, "Weekly")]
    [InlineData(8, -1, "Consecutive")]
    [InlineData(8, 1001, "Consecutive")]
    [InlineData(8, 1, "Monthly")]
    public void UnfulfillableRepetition_IsRefused(int day, int count, string pattern)
    {
        OccurrenceRepetition.Create(new DateOnly(2027, 3, day), Evening, TimeOnly.MinValue, count, pattern)
            .ShouldContainError(TrainingSessionErrorCodes.InvalidRepetition);
    }

    /// <summary>The last representable day cannot be followed by another date or by midnight.</summary>
    [Fact]
    public void TheCalendarLimit_IsARefusal()
    {
        OccurrenceRepetition.Create(DateOnly.MaxValue, Evening, new TimeOnly(23, 0), 2, "Consecutive")
            .ShouldContainError(TrainingSessionErrorCodes.InvalidRepetition);
        OccurrenceSchedule.CreateInBrusselsTime(DateOnly.MaxValue, Evening, TimeOnly.MinValue)
            .ShouldContainError(TrainingSessionErrorCodes.OccurrenceEndsBeforeItStarts);
        OccurrenceSchedule.CreateInBrusselsTime(DateOnly.MinValue, TimeOnly.MinValue, Evening)
            .ShouldContainError(TrainingSessionErrorCodes.LocalTimeDoesNotExist);
    }

    /// <summary>Midnight never turns two equal times into an all-day occurrence.</summary>
    [Theory]
    [InlineData(0, 0, 0)]
    [InlineData(21, 21, 0)]
    [InlineData(21, 0, 15)]
    public void OnlyAnEndAtMidnightMayCrossTheDateBoundary(int start, int end, int minutes)
    {
        OccurrenceRepetition.Create(new DateOnly(2027, 3, 1), new TimeOnly(start, 0), new TimeOnly(end, minutes), 1, "Weekly")
            .ShouldContainError(TrainingSessionErrorCodes.OccurrenceEndsBeforeItStarts);
    }
}
