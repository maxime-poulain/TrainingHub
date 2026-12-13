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
}
