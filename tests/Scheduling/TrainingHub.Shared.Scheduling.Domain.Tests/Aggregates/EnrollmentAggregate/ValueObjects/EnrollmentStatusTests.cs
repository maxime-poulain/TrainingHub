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

    /// <summary>
    /// ENR-52. With nothing scheduled ahead and an occurrence still to be given a date, a confirmed
    /// seat is held: the enrollment is neither active nor over. The last scheduled end is exclusive.
    /// </summary>
    [Fact]
    public void AwaitsNewDatesAt_WithNothingScheduledAhead_HoldsTheSeatWithoutActivity()
    {
        var now = Moments.Now;
        var confirmed = EnrollmentStatus.Confirmed;

        confirmed.AwaitsNewDatesAt(TrainingSessionStatus.Published, null, true, now).Should().BeTrue();
        confirmed.IsActiveAt(TrainingSessionStatus.Published, null, now).Should().BeFalse();

        confirmed.AwaitsNewDatesAt(TrainingSessionStatus.Published, now.AddTicks(1), true, now).Should().BeFalse();
        confirmed.IsActiveAt(TrainingSessionStatus.Published, now.AddTicks(1), now).Should().BeTrue();
        confirmed.AwaitsNewDatesAt(TrainingSessionStatus.Published, now, true, now).Should().BeTrue();
        confirmed.AwaitsNewDatesAt(TrainingSessionStatus.Published, now.AddTicks(-1), true, now).Should().BeTrue();
    }

    /// <summary>ENR-52. A session whose every occurrence kept its date is over once the last one ends: nothing is awaited.</summary>
    [Fact]
    public void AwaitsNewDatesAt_WithNoOccurrenceAwaitingADate_IsNeverTrue()
    {
        var now = Moments.Now;

        EnrollmentStatus.Confirmed.AwaitsNewDatesAt(TrainingSessionStatus.Published, now, false, now).Should().BeFalse();
        EnrollmentStatus.Confirmed.AwaitsNewDatesAt(TrainingSessionStatus.Published, now.AddDays(1), false, now).Should().BeFalse();
        EnrollmentStatus.Confirmed.AwaitsNewDatesAt(TrainingSessionStatus.Published, null, false, now).Should().BeFalse();
    }

    /// <summary>ENR-52. A seat given back, refused or lost holds nothing, and neither does a seat in a session that left the offer.</summary>
    [Fact]
    public void AwaitsNewDatesAt_OutsideAConfirmedSeatInAPublishedSession_IsNeverTrue()
    {
        var now = Moments.Now;

        EnrollmentStatus.Withdrawn.AwaitsNewDatesAt(TrainingSessionStatus.Published, null, true, now).Should().BeFalse();
        EnrollmentStatus.Refused.AwaitsNewDatesAt(TrainingSessionStatus.Published, null, true, now).Should().BeFalse();
        EnrollmentStatus.Excluded.AwaitsNewDatesAt(TrainingSessionStatus.Published, null, true, now).Should().BeFalse();
        EnrollmentStatus.Canceled.AwaitsNewDatesAt(TrainingSessionStatus.Canceled, null, true, now).Should().BeFalse();
        EnrollmentStatus.Confirmed.AwaitsNewDatesAt(TrainingSessionStatus.Canceled, null, true, now).Should().BeFalse();
        EnrollmentStatus.Confirmed.AwaitsNewDatesAt(TrainingSessionStatus.Completed, null, true, now).Should().BeFalse();
        EnrollmentStatus.Confirmed.AwaitsNewDatesAt(TrainingSessionStatus.Draft, null, true, now).Should().BeFalse();
    }
}
