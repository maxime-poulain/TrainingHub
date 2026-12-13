using TrainingHub.Shared.Scheduling.Domain.Aggregates.TrainingSessionAggregate.ValueObjects;

namespace TrainingHub.Shared.Scheduling.Domain.Tests.Helpers;

/// <summary>
/// The instants the tests are written around, so that no test reads a clock.
/// </summary>
/// <remarks>
/// Everything is laid out from one present instant: enrollment opened a week ago and closes in
/// twenty days, and the first occurrence starts in thirty.
/// </remarks>
public static class Moments
{
    /// <summary>
    /// The present instant of every test.
    /// </summary>
    public static readonly DateTimeOffset Now = new(2027, 3, 1, 8, 0, 0, TimeSpan.Zero);

    /// <summary>
    /// A three-hour schedule starting a number of days and hours after <see cref="Now"/>.
    /// </summary>
    public static OccurrenceSchedule ScheduleIn(int days, int hours = 0)
    {
        var start = Now.AddDays(days).AddHours(hours);

        return OccurrenceSchedule.Create(start, start.AddHours(3)).ShouldBeSuccess();
    }

    /// <summary>
    /// An enrollment period that opened a week before <see cref="Now"/> and closes twenty days
    /// after it.
    /// </summary>
    public static EnrollmentPeriod OpenEnrollment()
        => EnrollmentPeriod.Create(Now.AddDays(-7), Now.AddDays(20)).ShouldBeSuccess();
}
