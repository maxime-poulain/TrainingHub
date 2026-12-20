using AwesomeAssertions;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.EnrollmentAggregate.ValueObjects;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.TrainingSessionAggregate.ValueObjects;
using TrainingHub.Shared.Scheduling.Domain.Tests.Helpers;
using Xunit;

namespace TrainingHub.Shared.Scheduling.Domain.Tests.Aggregates.EnrollmentAggregate.ValueObjects;

/// <summary>Activity is a time-bound decision. Confirmation survives the last occurrence.</summary>
public sealed class EnrollmentStatusTests
{
    /// <summary>The last scheduled end is exclusive even while completion is pending.</summary>
    [Fact]
    public void ActivityEndsAtTheLastEnd()
    {
        var end = Moments.Now;
        var confirmed = EnrollmentStatus.Confirmed;
        confirmed.IsActiveAt(TrainingSessionStatus.Published, end, end.AddTicks(-1)).Should().BeTrue();
        confirmed.IsActiveAt(TrainingSessionStatus.Published, end, end).Should().BeFalse();
        confirmed.IsActiveAt(TrainingSessionStatus.Published, end, end.AddTicks(1)).Should().BeFalse();
        confirmed.IsActiveAt(TrainingSessionStatus.Published, null, end).Should().BeFalse();
    }

    /// <summary>Neither a future end nor a confirmed seat alone grants activity.</summary>
    [Fact]
    public void OnlyConfirmedEnrollmentsInPublishedSessionsCanBeActive()
    {
        var end = Moments.Now.AddDays(1);
        EnrollmentStatus.Withdrawn.IsActiveAt(TrainingSessionStatus.Published, end, Moments.Now).Should().BeFalse();
        EnrollmentStatus.Canceled.IsActiveAt(TrainingSessionStatus.Published, end, Moments.Now).Should().BeFalse();
        EnrollmentStatus.Confirmed.IsActiveAt(TrainingSessionStatus.Completed, end, Moments.Now).Should().BeFalse();
        EnrollmentStatus.Confirmed.IsActiveAt(TrainingSessionStatus.Canceled, end, Moments.Now).Should().BeFalse();
        EnrollmentStatus.Confirmed.IsActiveAt(TrainingSessionStatus.Draft, end, Moments.Now).Should().BeFalse();
    }
}
