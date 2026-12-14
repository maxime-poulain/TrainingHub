using AwesomeAssertions;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.TrainingSessionAggregate;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.TrainingSessionAggregate.ValueObjects;
using TrainingHub.Shared.Scheduling.Domain.Tests.Helpers;
using Xunit;

namespace TrainingHub.Shared.Scheduling.Domain.Tests.Aggregates.TrainingSessionAggregate.ValueObjects;

/// <summary>
/// Behavior covered for <c>EnrollmentPeriod</c>.
/// </summary>
public sealed class EnrollmentPeriodTests
{
    private static readonly DateTimeOffset Opening = new(2027, 4, 1, 8, 0, 0, TimeSpan.Zero);

    /// <summary>
    /// Create, a close at or before the opening, is refused.
    /// </summary>
    [Theory]
    [InlineData(0)]
    [InlineData(-1)]
    public void Create_ACloseAtOrBeforeTheOpening_IsRefused(int daysAfterTheOpening)
    {
        EnrollmentPeriod.Create(Opening, Opening.AddDays(daysAfterTheOpening))
            .ShouldContainError(TrainingSessionErrorCodes.EnrollmentClosesBeforeItOpens);
    }

    /// <summary>
    /// The period, at its bounds, includes the opening instant and excludes the closing one.
    /// </summary>
    [Fact]
    public void ThePeriod_AtItsBounds_IncludesTheOpeningInstantAndExcludesTheClosingOne()
    {
        var period = EnrollmentPeriod.Create(Opening, Opening.AddDays(10)).ShouldBeSuccess();

        period.HasOpenedAt(Opening.AddSeconds(-1)).Should().BeFalse();
        period.HasOpenedAt(Opening).Should().BeTrue();
        period.HasClosedAt(Opening.AddDays(10).AddSeconds(-1)).Should().BeFalse();
        period.HasClosedAt(Opening.AddDays(10)).Should().BeTrue();
    }

    /// <summary>
    /// Create in Brussels time, in winter and in summer, applies the offset of each day.
    /// </summary>
    [Fact]
    public void CreateInBrusselsTime_InWinterAndInSummer_AppliesTheOffsetOfEachDay()
    {
        var period = EnrollmentPeriod
            .CreateInBrusselsTime(new DateOnly(2027, 1, 15), new TimeOnly(9, 0), new DateOnly(2027, 6, 15), new TimeOnly(18, 0))
            .ShouldBeSuccess();

        period.OpensAt.Should().Be(new DateTimeOffset(2027, 1, 15, 8, 0, 0, TimeSpan.Zero));
        period.ClosesAt.Should().Be(new DateTimeOffset(2027, 6, 15, 16, 0, 0, TimeSpan.Zero));
    }

    /// <summary>
    /// Create in Brussels time, the hour the clocks skip in spring, is refused.
    /// </summary>
    [Fact]
    public void CreateInBrusselsTime_TheHourTheClocksSkipInSpring_IsRefused()
    {
        EnrollmentPeriod
            .CreateInBrusselsTime(new DateOnly(2027, 3, 28), new TimeOnly(2, 30), new DateOnly(2027, 4, 2), new TimeOnly(18, 0))
            .ShouldContainError(TrainingSessionErrorCodes.LocalTimeDoesNotExist);
    }

    /// <summary>
    /// Create in Brussels time, a close before the opening, is refused like any other period.
    /// </summary>
    [Fact]
    public void CreateInBrusselsTime_ACloseBeforeTheOpening_IsRefused()
    {
        EnrollmentPeriod
            .CreateInBrusselsTime(new DateOnly(2027, 4, 2), new TimeOnly(9, 0), new DateOnly(2027, 4, 1), new TimeOnly(18, 0))
            .ShouldContainError(TrainingSessionErrorCodes.EnrollmentClosesBeforeItOpens);
    }
}
