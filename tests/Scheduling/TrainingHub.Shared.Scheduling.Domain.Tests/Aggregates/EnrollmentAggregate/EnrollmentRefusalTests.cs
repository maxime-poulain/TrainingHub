using AwesomeAssertions;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.EnrollmentAggregate;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.EnrollmentAggregate.DomainEvents;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.EnrollmentAggregate.ValueObjects;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.TrainingSessionAggregate;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.TrainingSessionAggregate.ValueObjects;
using TrainingHub.Shared.Scheduling.Domain.Tests.Helpers;
using Xunit;

namespace TrainingHub.Shared.Scheduling.Domain.Tests.Aggregates.EnrollmentAggregate;

/// <summary>A trainer's refusal ends one enrollment and returns the seats it held (ADR 0147).</summary>
public sealed class EnrollmentRefusalTests
{
    private static readonly ConductMotive Motive = ConductMotive.Create("Other", "Confidential").ShouldBeSuccess();

    /// <summary>The last instant before the start still allows refusal, even after a seat change.</summary>
    [Fact]
    public async Task Refuse_BeforeTheFirstStart_ReturnsEachSeatAndOwesTheFullAgreedPrice()
    {
        var (session, _) = Sessions.PublishedOverTwoDays();
        var enrollment = await EnrollAsync(session);
        var first = session.Occurrences.MinBy(day => day.Schedule.StartsAt)!;
        EnrollmentDomainService.ChangeSeat(session, enrollment, first.Id, DeliveryChoice.Remote, Moments.Now)
            .ShouldBeSuccess();
        enrollment.ClearDomainEvents();
        var now = first.Schedule.StartsAt.AddTicks(-1);

        EnrollmentDomainService.Refuse(session, enrollment, Motive, now).ShouldBeSuccess();

        session.Occupancy.Should().Be(SeatOccupancy.Empty);
        session.Occurrences.Should().OnlyContain(day => day.Occupancy == OccurrenceOccupancy.Empty);
        session.HasEverHadAnEnrollment.Should().BeTrue();
        enrollment.SeatChanges.Should().ContainSingle();
        enrollment.Status.Should().Be(EnrollmentStatus.Refused);
        enrollment.RefusedAt.Should().Be(now);
        enrollment.RefusalMotive.Should().Be(Motive);
        enrollment.RefusalRefundDue.Should().Be(Prices.Standard);
        enrollment.RefusalRefundDue!.AmountIncludingVat.Should().Be(544.50m);
        enrollment.WithdrawnAt.Should().BeNull();
        enrollment.CanceledAt.Should().BeNull();
        enrollment.DomainEvents.OfType<EnrollmentRefusedDomainEvent>().Should().ContainSingle().Which.Should().Be(new EnrollmentRefusedDomainEvent(
            enrollment.Id, session.Id, enrollment.Participant, session.TrainerId, session.TrainingId));
    }

    /// <summary>A late worker and a punctual worker reach the same verdict for a departure at closing.</summary>
    [Theory]
    [InlineData(-1, false)]
    [InlineData(0, false)]
    [InlineData(0, true)]
    [InlineData(1, false)]
    [InlineData(1, true)]
    public async Task Refuse_AroundTheClose_UsesTheCountAtTheClose(long ticks, bool workerFirst)
    {
        var (session, calendar) = Sessions.Published();
        var enrollment = await EnrollAsync(session);
        await EnrollAsync(session);
        var close = session.EnrollmentPeriod!.ClosesAt;
        if (workerFirst)
        {
            TrainingSessionPlanningDomainService.SettleEnrollment(session, calendar, close).ShouldBeSuccess();
        }

        EnrollmentDomainService.Refuse(session, enrollment, Motive, close.AddTicks(ticks)).ShouldBeSuccess();

        session.EnrollmentSettled.Should().Be(ticks >= 0);
        TrainingSessionPlanningDomainService.SettleEnrollment(session, calendar, close.AddSeconds(15)).ShouldBeSuccess();
        session.Status.Should().Be(ticks < 0 ? TrainingSessionStatus.Canceled : TrainingSessionStatus.Published);
        session.Occupancy.Total.Should().Be(1);
        calendar.Commitments.Should().HaveCount(ticks < 0 ? 0 : 1);
    }

    /// <summary>Moving a sitting once it has started cannot reopen the refusal window.</summary>
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task Refuse_AtTheFirstStartOrAfterAnInterruption_ChangesNothing(bool interrupted)
    {
        var (session, calendar) = Sessions.Published();
        var enrollment = await EnrollAsync(session);
        var start = session.Occurrences.Single().Schedule.StartsAt;
        if (interrupted)
        {
            TrainingSessionPlanningDomainService.RescheduleOccurrence(session, calendar, session.OnlyOccurrenceId(),
                Moments.ScheduleIn(40), RescheduleReason.Unforeseen, Cancellations.Trainer, start).ShouldBeSuccess();
        }

        enrollment.ClearDomainEvents();
        session.ClearDomainEvents();
        var now = interrupted ? start.AddTicks(1) : start;
        EnrollmentDomainService.Refuse(session, enrollment, Motive, now).ShouldContainError(EnrollmentErrorCodes.SessionStarted);

        enrollment.Status.Should().Be(EnrollmentStatus.Confirmed);
        enrollment.RefusalMotive.Should().BeNull();
        enrollment.RefusedAt.Should().BeNull();
        enrollment.RefusalRefundDue.Should().BeNull();
        session.Occupancy.Total.Should().Be(1);
        enrollment.DomainEvents.Should().BeEmpty();
        session.DomainEvents.Should().BeEmpty();
    }

    /// <summary>
    /// The former start of a class that awaits a new date closes nothing: the trainer still refuses
    /// until the instant before the next class, and every seat is given back once (ENR-35, #386).
    /// </summary>
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task Refuse_PastTheFormerStartOfAPostponedClass_ReturnsEachSeatAndOwesTheFullPrice(bool lastInstant)
    {
        var (session, days) = PostponedFirstClass();
        var enrollment = await EnrollAsync(session);
        await EnrollAsync(session);
        var now = lastInstant ? days[1].Schedule.StartsAt.AddTicks(-1) : days[0].Schedule.StartsAt;

        EnrollmentDomainService.CheckSeatCanBeGivenBack(session, enrollment, now).ShouldBeSuccess();
        EnrollmentDomainService.Refuse(session, enrollment, Motive, now).ShouldBeSuccess();

        enrollment.Status.Should().Be(EnrollmentStatus.Refused);
        enrollment.RefusedAt.Should().Be(now);
        enrollment.RefusalRefundDue.Should().Be(Prices.Standard);
        session.Occupancy.Total.Should().Be(1);
        session.Occurrences.Should().OnlyContain(day => day.Occupancy.Total == 1);
        EnrollmentDomainService.CheckSeatCanBeGivenBack(session, enrollment, now)
            .ShouldContainError(EnrollmentErrorCodes.NotActive);
    }

    /// <summary>The next class still closes the refusal at its start, whatever awaits a new date before it.</summary>
    [Fact]
    public async Task Refuse_AtTheStartOfTheNextClass_IsRefused_WhateverAwaitsANewDate()
    {
        var (session, days) = PostponedFirstClass();
        var enrollment = await EnrollAsync(session);
        var now = days[1].Schedule.StartsAt;

        EnrollmentDomainService.CheckSeatCanBeGivenBack(session, enrollment, now)
            .ShouldContainError(EnrollmentErrorCodes.SessionStarted);
        EnrollmentDomainService.Refuse(session, enrollment, Motive, now)
            .ShouldContainError(EnrollmentErrorCodes.SessionStarted);

        enrollment.Status.Should().Be(EnrollmentStatus.Confirmed);
        session.Occupancy.Total.Should().Be(1);
    }

    /// <summary>Neither a second decision nor a withdrawal can replace a refusal.</summary>
    [Fact]
    public async Task Refuse_AlreadyRefused_PreservesTheFirstDecision()
    {
        var (session, _) = Sessions.Published();
        var enrollment = await EnrollAsync(session);
        await EnrollAsync(session);
        EnrollmentDomainService.Refuse(session, enrollment, Motive, Moments.Now).ShouldBeSuccess();
        enrollment.ClearDomainEvents();
        var later = Moments.Now.AddDays(1);
        var another = ConductMotive.Create("NotProactive", null).ShouldBeSuccess();

        EnrollmentDomainService.Refuse(session, enrollment, another, later).ShouldContainError(EnrollmentErrorCodes.NotActive);
        EnrollmentDomainService.Withdraw(session, enrollment, later).ShouldContainError(EnrollmentErrorCodes.NotActive);
        EnrollmentDomainService.ChangeSeat(session, enrollment, session.OnlyOccurrenceId(), DeliveryChoice.Remote, later)
            .ShouldContainError(EnrollmentErrorCodes.NotActive);

        enrollment.RefusedAt.Should().Be(Moments.Now);
        enrollment.RefusalMotive.Should().Be(Motive);
        enrollment.Status.Should().Be(EnrollmentStatus.Refused);
        session.Occupancy.Total.Should().Be(1);
        enrollment.DomainEvents.Should().BeEmpty();
    }

    /// <summary>A trainer cannot convert a participant's withdrawal to a refusal.</summary>
    [Fact]
    public async Task Refuse_AlreadyWithdrawn_PreservesTheWithdrawal()
    {
        var (session, _) = Sessions.Published();
        var enrollment = await EnrollAsync(session);
        EnrollmentDomainService.Withdraw(session, enrollment, Moments.Now).ShouldBeSuccess();
        enrollment.ClearDomainEvents();

        EnrollmentDomainService.Refuse(session, enrollment, Motive, Moments.Now).ShouldContainError(EnrollmentErrorCodes.NotActive);

        enrollment.Status.Should().Be(EnrollmentStatus.Withdrawn);
        enrollment.RefusedAt.Should().BeNull();
        enrollment.RefusalMotive.Should().BeNull();
        enrollment.RefusalRefundDue.Should().BeNull();
        enrollment.DomainEvents.Should().BeEmpty();
        session.Occupancy.Should().Be(SeatOccupancy.Empty);
    }

    /// <summary>A canceled session cannot give back a seat held at cancellation.</summary>
    [Fact]
    public async Task Refuse_AfterCancellation_KeepsTheSeatCounted()
    {
        var (session, calendar) = Sessions.Published();
        var enrollment = await EnrollAsync(session);
        TrainingSessionPlanningDomainService.Cancel(session, calendar, Cancellations.ByTheTrainer(Moments.Now))
            .ShouldBeSuccess();
        EnrollmentDomainService.CancelWithItsSession(session, enrollment).ShouldBeSuccess();
        enrollment.ClearDomainEvents();

        EnrollmentDomainService.Refuse(session, enrollment, Motive, Moments.Now)
            .ShouldContainError(TrainingSessionErrorCodes.Canceled);

        enrollment.Status.Should().Be(EnrollmentStatus.Canceled);
        enrollment.RefusedAt.Should().BeNull();
        enrollment.RefusalMotive.Should().BeNull();
        enrollment.DomainEvents.Should().BeEmpty();
        session.Occupancy.Total.Should().Be(1);
    }

    /// <summary>A mismatched pair of aggregates cannot release another participant's seat.</summary>
    [Fact]
    public async Task Refuse_FromAnotherSession_ThrowsBeforeAnyChange()
    {
        var (session, _) = Sessions.Published();
        var (other, _) = Sessions.Published();
        var enrollment = await EnrollAsync(session);
        await EnrollAsync(other);
        enrollment.ClearDomainEvents();

        var act = () => EnrollmentDomainService.Refuse(other, enrollment, Motive, Moments.Now);

        act.Should().Throw<ArgumentException>();
        enrollment.Status.Should().Be(EnrollmentStatus.Confirmed);
        enrollment.DomainEvents.Should().BeEmpty();
        other.Occupancy.Total.Should().Be(1);
        session.Occupancy.Total.Should().Be(1);
    }

    /// <summary>A refusal bars re-enrollment even when the session still has seats.</summary>
    [Fact]
    public async Task EnrollAsync_AfterRefusal_DoesNotReserveAnotherSeat()
    {
        var (session, _) = Sessions.Published();
        var result = await EnrollmentDomainService.EnrollAsync(session, EnrollmentId.Generate(), UserId.Generate(),
            null, DeliveryChoice.Onsite, new ParticipantVerifications(), new EnrollmentQuestions(wasRefused: true), Moments.Now);

        result.ShouldContainError(EnrollmentErrorCodes.RefusedByTheTrainer);
        session.Occupancy.Should().Be(SeatOccupancy.Empty);
        session.DomainEvents.Should().BeEmpty();
    }

    /// <summary>At twelve calendar months in UTC, remove just the confidential reason.</summary>
    [Fact]
    public async Task RemoveExpiredRefusalMotive_AtTheCutoff_KeepsTheRefusalAndRefund()
    {
        var (session, _) = Sessions.Published();
        var enrollment = await EnrollAsync(session);
        var now = Moments.Now.AddDays(1);
        EnrollmentDomainService.Refuse(session, enrollment, Motive, now).ShouldBeSuccess();
        enrollment.ClearDomainEvents();
        var cutoff = now.AddMonths(12);

        enrollment.RemoveExpiredRefusalMotive(cutoff.AddTicks(-1)).ShouldBeSuccess();
        enrollment.RefusalMotive.Should().Be(Motive);
        enrollment.RemoveExpiredRefusalMotive(cutoff).ShouldBeSuccess();
        enrollment.RefusalMotive.Should().BeNull();
        enrollment.RemoveExpiredRefusalMotive(cutoff.AddTicks(1)).ShouldBeSuccess();
        enrollment.Status.Should().Be(EnrollmentStatus.Refused);
        enrollment.RefusedAt.Should().Be(now);
        enrollment.RefusalRefundDue.Should().Be(enrollment.AgreedPrice);
        enrollment.DomainEvents.Should().BeEmpty();
    }

    // A session of two classes whose first one was postponed without a new date.
    private static (TrainingSession Session, TrainingOccurrence[] Days) PostponedFirstClass()
    {
        var (session, calendar) = Sessions.PublishedOverTwoDays();
        TrainingOccurrence[] days = [.. session.Occurrences.OrderBy(day => day.Schedule.StartsAt)];
        TrainingSessionPlanningDomainService.PostponeWithoutDate(session, calendar, days[0].Id, Moments.Now).ShouldBeSuccess();

        return (session, days);
    }

    private static async Task<Enrollment> EnrollAsync(TrainingSession session)
        => (await EnrollmentDomainService.EnrollAsync(session, EnrollmentId.Generate(), UserId.Generate(),
            null, DeliveryChoice.Onsite, new ParticipantVerifications(), new EnrollmentQuestions(), Moments.Now))
            .ShouldBeSuccess();
}
