using AwesomeAssertions;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.EnrollmentAggregate;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.EnrollmentAggregate.ValueObjects;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.TrainingSessionAggregate;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.TrainingSessionAggregate.ValueObjects;
using TrainingHub.Shared.Scheduling.Domain.Tests.Helpers;
using Xunit;

namespace TrainingHub.Shared.Scheduling.Domain.Tests.Aggregates.EnrollmentAggregate.ValueObjects;

/// <summary>
/// Behavior covered for <see cref="OccurrenceSeatChange"/>: one change of seat for one day, and the
/// seat a list of them leaves a participant in (ADR 0142).
/// </summary>
public sealed class OccurrenceSeatChangeTests
{
    private readonly TrainingOccurrenceId _day = TrainingOccurrenceId.Generate();

    /// <summary>
    /// A change keeps the day, both seats and the instant, which it stores in universal time.
    /// </summary>
    [Fact]
    public void Create_FromOneSeatToTheOther_KeepsBothSeatsAndTheInstantInUniversalTime()
    {
        var inBrussels = new DateTimeOffset(2027, 3, 1, 9, 0, 0, TimeSpan.FromHours(1));

        var change = OccurrenceSeatChange.Create(_day, DeliveryChoice.Onsite, DeliveryChoice.Remote, inBrussels)
            .ShouldBeSuccess();

        change.TrainingOccurrenceId.Should().Be(_day);
        change.PreviousSeat.Should().Be(DeliveryChoice.Onsite);
        change.NewSeat.Should().Be(DeliveryChoice.Remote);
        change.ChangedAt.Should().Be(inBrussels);
        change.ChangedAt.Offset.Should().Be(TimeSpan.Zero);
    }

    /// <summary>
    /// A change that leaves the participant where they were is not one.
    /// </summary>
    [Fact]
    public void Create_ToTheSameSeat_IsRefused()
    {
        OccurrenceSeatChange.Create(_day, DeliveryChoice.Remote, DeliveryChoice.Remote, Moments.Now)
            .ShouldContainError(EnrollmentErrorCodes.SeatUnchanged);
    }

    /// <summary>
    /// Two changes saying the same thing are the same change.
    /// </summary>
    [Fact]
    public void TwoChangesOfTheSameDaySeatsAndInstant_AreEqual()
    {
        var change = Change(_day, DeliveryChoice.Onsite, at: Moments.Now);

        change.Should().Be(Change(_day, DeliveryChoice.Onsite, at: Moments.Now));
        change.Should().NotBe(Change(_day, DeliveryChoice.Onsite, at: Moments.Now.AddMinutes(1)));
        change.Should().NotBe(Change(TrainingOccurrenceId.Generate(), DeliveryChoice.Onsite, at: Moments.Now));
    }

    /// <summary>
    /// The seat held on a day is the one the last change for that day took.
    /// </summary>
    [Fact]
    public void SeatOn_ADayChangedSeveralTimes_IsTheSeatOfTheLastChange()
    {
        OccurrenceSeatChange[] changes =
        [
            Change(_day, DeliveryChoice.Remote, at: Moments.Now),
            Change(TrainingOccurrenceId.Generate(), DeliveryChoice.Remote, at: Moments.Now.AddHours(1)),
            Change(_day, DeliveryChoice.Onsite, at: Moments.Now.AddHours(2)),
        ];

        OccurrenceSeatChange.SeatOn(changes, _day, enrolledSeat: DeliveryChoice.Remote)
            .Should().Be(DeliveryChoice.Onsite);
    }

    /// <summary>
    /// A day the participant never changed is held in the seat they enrolled in.
    /// </summary>
    [Fact]
    public void SeatOn_ADayNeverChanged_IsTheSeatEnrolledIn()
    {
        OccurrenceSeatChange[] changes = [Change(TrainingOccurrenceId.Generate(), DeliveryChoice.Onsite, at: Moments.Now)];

        OccurrenceSeatChange.SeatOn(changes, _day, enrolledSeat: DeliveryChoice.Remote)
            .Should().Be(DeliveryChoice.Remote);
        OccurrenceSeatChange.SeatOn([], _day, enrolledSeat: DeliveryChoice.Onsite)
            .Should().Be(DeliveryChoice.Onsite);
    }

    private static OccurrenceSeatChange Change(TrainingOccurrenceId day, DeliveryChoice to, DateTimeOffset at)
        => OccurrenceSeatChange.Create(day, to.Other, to, at).ShouldBeSuccess();
}
