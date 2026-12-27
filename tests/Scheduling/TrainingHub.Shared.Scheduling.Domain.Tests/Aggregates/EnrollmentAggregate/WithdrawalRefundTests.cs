using AwesomeAssertions;
using TrainingHub.Shared.Common.Results;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.EnrollmentAggregate;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.EnrollmentAggregate.ValueObjects;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.TrainingSessionAggregate;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.TrainingSessionAggregate.ValueObjects;
using TrainingHub.Shared.Scheduling.Domain.Tests.Helpers;
using Xunit;

namespace TrainingHub.Shared.Scheduling.Domain.Tests.Aggregates.EnrollmentAggregate;

/// <summary>
/// FIN-26 to FIN-28. A participant who withdraws at least seven days before the first class is owed
/// the agreed price, and what they are owed is settled there (ADR 0227).
/// </summary>
public sealed class WithdrawalRefundTests
{
    /// <summary>The refund deadline is refunded, and the next instant is not. Both withdrawals go through.</summary>
    /// <param name="ticksFromTheDeadline">When the participant withdraws, counted from seven days before the first class.</param>
    /// <param name="refunded">Whether they are owed the agreed price.</param>
    [Theory]
    [InlineData(-TimeSpan.TicksPerDay, true)]
    [InlineData(-1, true)]
    [InlineData(0, true)]
    [InlineData(1, false)]
    [InlineData(TimeSpan.TicksPerSecond, false)]
    public async Task Withdraw_AroundTheRefundDeadline_IsRefundedUntilThatInstantIncluded(long ticksFromTheDeadline, bool refunded)
    {
        var (session, _) = Sessions.PublishedOverTwoDays();
        var enrollment = await EnrollAsync(session);
        var deadline = session.FirstScheduledStart!.Value.AddDays(-7);

        EnrollmentDomainService.Withdraw(session, enrollment, deadline.AddTicks(ticksFromTheDeadline)).ShouldBeSuccess();

        enrollment.Status.Should().Be(EnrollmentStatus.Withdrawn);
        enrollment.WithdrawnWithRefund.Should().Be(refunded);
        enrollment.WithdrawalRefundDue.Should().Be(refunded ? enrollment.AgreedPrice : null);
        enrollment.RefusalRefundDue.Should().BeNull();
        session.Occupancy.Total.Should().Be(0);
    }

    /// <summary>Seven times 24 hours cross the change of clocks: a class at 9:00 in Brussels gives a deadline at 8:00.</summary>
    [Fact]
    public void RefundDeadlineOf_AcrossTheChangeOfClocks_CountsElapsedHours()
    {
        var start = new DateTimeOffset(2027, 4, 1, 9, 0, 0, TimeSpan.FromHours(2));

        Enrollment.RefundDeadlineOf(start)
            .Should().Be(new DateTimeOffset(2027, 3, 25, 8, 0, 0, TimeSpan.FromHours(1)));
    }

    /// <summary>While every class awaits a new date no deadline can be counted, and the withdrawal is refunded.</summary>
    [Fact]
    public async Task Withdraw_WhileEveryClassAwaitsANewDate_IsRefunded()
    {
        var (session, calendar) = Sessions.PublishedOverTwoDays();
        var enrollment = await EnrollAsync(session);
        var eve = session.FirstScheduledStart!.Value.AddDays(-1);
        foreach (var day in session.Occurrences.ToArray())
        {
            TrainingSessionPlanningDomainService.PostponeWithoutDate(session, calendar, day.Id, eve).ShouldBeSuccess();
        }

        EnrollmentDomainService.Withdraw(session, enrollment, eve, refundExpected: true).ShouldBeSuccess();

        Enrollment.RefundDeadlineOf(session.FirstScheduledStart).Should().BeNull();
        enrollment.WithdrawalRefundDue.Should().Be(enrollment.AgreedPrice);
    }

    /// <summary>With the first class awaiting a new date, the deadline is counted from the next one.</summary>
    [Fact]
    public async Task Withdraw_OnceTheFirstClassAwaitsANewDate_CountsFromTheNextOne()
    {
        var (session, calendar) = Sessions.PublishedOverTwoDays();
        var inTime = await EnrollAsync(session);
        var late = await EnrollAsync(session);
        var days = session.Occurrences.OrderBy(day => day.Schedule.StartsAt).ToArray();
        var deadline = days[1].Schedule.StartsAt.AddDays(-7);
        TrainingSessionPlanningDomainService.PostponeWithoutDate(session, calendar, days[0].Id, Moments.Now).ShouldBeSuccess();

        EnrollmentDomainService.Withdraw(session, inTime, deadline).ShouldBeSuccess();
        EnrollmentDomainService.Withdraw(session, late, deadline.AddTicks(1)).ShouldBeSuccess();

        inTime.WithdrawalRefundDue.Should().NotBeNull();
        late.WithdrawalRefundDue.Should().BeNull();
    }

    /// <summary>The schedule in force at the withdrawal counts, and nothing decided afterward changes what it settled.</summary>
    [Fact]
    public async Task Withdraw_FollowsTheScheduleInForce_AndLaterChangesSettleNothing()
    {
        var (session, calendar) = Sessions.Published(Deliveries.Hybrid());
        var early = await EnrollAsync(session);
        var tooLate = await EnrollAsync(session);
        var afterTheMove = await EnrollAsync(session);
        var firstDeadline = session.FirstScheduledStart!.Value.AddDays(-7);
        EnrollmentDomainService.Withdraw(session, early, firstDeadline).ShouldBeSuccess();
        EnrollmentDomainService.Withdraw(session, tooLate, firstDeadline.AddHours(1)).ShouldBeSuccess();

        TrainingSessionPlanningDomainService.RescheduleOccurrence(session, calendar, session.OnlyOccurrenceId(),
            Moments.ScheduleIn(60), RescheduleReason.Unforeseen, UserId.Generate(), firstDeadline.AddHours(2)).ShouldBeSuccess();
        EnrollmentDomainService.Withdraw(session, afterTheMove, firstDeadline.AddHours(3)).ShouldBeSuccess();
        TrainingSessionPlanningDomainService.Cancel(
            session, calendar, Cancellations.ByTheTrainer(firstDeadline.AddHours(4))).ShouldBeSuccess();

        early.WithdrawalRefundDue.Should().Be(early.AgreedPrice);
        tooLate.WithdrawalRefundDue.Should().BeNull();
        afterTheMove.WithdrawalRefundDue.Should().Be(afterTheMove.AgreedPrice);
    }

    /// <summary>A second withdrawal is refused and leaves the refund of the first, due once.</summary>
    [Fact]
    public async Task Withdraw_Twice_LeavesTheRefundOfTheFirst()
    {
        var (session, _) = Sessions.Published();
        var enrollment = await EnrollAsync(session);
        EnrollmentDomainService.Withdraw(session, enrollment, Moments.Now).ShouldBeSuccess();

        EnrollmentDomainService.Withdraw(session, enrollment, session.FirstScheduledStart!.Value.AddDays(-1))
            .ShouldContainError(EnrollmentErrorCodes.NotActive);

        enrollment.WithdrawalRefundDue.Should().Be(enrollment.AgreedPrice);
    }

    /// <summary>Each enrollment settles its own refund: one owed in time stays, whatever a later one in the same session does.</summary>
    [Fact]
    public async Task Withdraw_AfterEnrollingAgain_SettlesEachEnrollmentAlone()
    {
        var (session, _) = Sessions.Published();
        var first = await EnrollAsync(session);
        EnrollmentDomainService.Withdraw(session, first, Moments.Now.AddHours(1)).ShouldBeSuccess();
        var second = (await EnrollmentDomainService.EnrollAsync(session, EnrollmentId.Generate(), first.Participant, null,
            DeliveryChoice.Onsite, new ParticipantVerifications(), new EnrollmentQuestions(), Moments.Now.AddHours(2))).ShouldBeSuccess();

        EnrollmentDomainService.Withdraw(session, second, session.FirstScheduledStart!.Value.AddDays(-6)).ShouldBeSuccess();

        first.WithdrawalRefundDue.Should().Be(first.AgreedPrice);
        second.WithdrawalRefundDue.Should().BeNull();
    }

    /// <summary>A class declined takes nothing off the refund, and moves no deadline.</summary>
    [Fact]
    public async Task Withdraw_AfterDecliningAMovedClass_IsRefundedInFull()
    {
        var (session, calendar) = Sessions.PublishedOverTwoDays();
        var enrollment = await EnrollAsync(session);
        var late = await EnrollAsync(session);
        var first = session.Occurrences.MinBy(day => day.Schedule.StartsAt)!;
        TrainingSessionPlanningDomainService.RescheduleOccurrence(session, calendar, first.Id,
            Moments.ScheduleIn(29), RescheduleReason.Unforeseen, UserId.Generate(), Moments.Now.AddMinutes(1)).ShouldBeSuccess();
        foreach (var declining in new[] { enrollment, late })
        {
            EnrollmentDomainService.DeclineOccurrence(
                session, declining, first.Id, first.Schedule.StartsAt, Moments.Now.AddHours(1)).ShouldBeSuccess();
        }

        var deadline = first.Schedule.StartsAt.AddDays(-7);
        EnrollmentDomainService.Withdraw(session, enrollment, deadline).ShouldBeSuccess();
        EnrollmentDomainService.Withdraw(session, late, deadline.AddTicks(1)).ShouldBeSuccess();

        session.FirstScheduledStart.Should().Be(first.Schedule.StartsAt, "the class declined is still the first of the session");
        enrollment.WithdrawalRefundDue.Should().Be(enrollment.AgreedPrice);
        late.WithdrawalRefundDue.Should().BeNull();
    }

    /// <summary>A free session owes nothing, however early the withdrawal.</summary>
    [Fact]
    public async Task Withdraw_FromAFreeSession_OwesNothing()
    {
        var (session, calendar) = Sessions.ReadyDraft();
        session.ChangePrice(Price.Create(0m, 0).ShouldBeSuccess()).ShouldBeSuccess();
        session.PublishOnOffer(calendar, Moments.Now).ShouldBeSuccess();
        var enrollment = await EnrollAsync(session);

        EnrollmentDomainService.Withdraw(session, enrollment, Moments.Now).ShouldBeSuccess();

        enrollment.WithdrawnWithRefund.Should().BeFalse();
        enrollment.WithdrawalRefundDue.Should().BeNull();
    }

    /// <summary>
    /// A participant told of a refund that is no longer due keeps their seat, and nothing is
    /// announced. Told of none, they withdraw, and are refunded all the same if they still are in time.
    /// </summary>
    [Fact]
    public async Task Withdraw_ExpectingARefundNoLongerDue_IsRefused()
    {
        var (session, _) = Sessions.Published();
        var enrollment = await EnrollAsync(session);
        var unaware = await EnrollAsync(session);
        var deadline = session.FirstScheduledStart!.Value.AddDays(-7);
        enrollment.ClearDomainEvents();

        EnrollmentDomainService.Withdraw(session, enrollment, deadline.AddMinutes(1), refundExpected: true)
            .ShouldContainError(EnrollmentErrorCodes.RefundNoLongerDue);

        enrollment.Status.Should().Be(EnrollmentStatus.Confirmed);
        enrollment.WithdrawnAt.Should().BeNull();
        enrollment.DomainEvents.Should().BeEmpty();
        session.Occupancy.Total.Should().Be(2);

        EnrollmentDomainService.Withdraw(session, enrollment, deadline.AddMinutes(2)).ShouldBeSuccess();
        EnrollmentDomainService.Withdraw(session, unaware, deadline).ShouldBeSuccess();
        enrollment.WithdrawalRefundDue.Should().BeNull();
        unaware.WithdrawalRefundDue.Should().NotBeNull();
    }

    /// <summary>A session that has begun answers first, whatever refund was expected.</summary>
    [Fact]
    public async Task Withdraw_OnceTheSessionHasBegun_SaysSoBeforeTheRefund()
    {
        var (session, _) = Sessions.Published();
        var enrollment = await EnrollAsync(session);

        EnrollmentDomainService.Withdraw(session, enrollment, session.FirstScheduledStart!.Value, refundExpected: true)
            .ShouldContainError(EnrollmentErrorCodes.SessionStarted);
    }

    /// <summary>The seat of an erased account is refunded as a withdrawal at that instant would be.</summary>
    /// <param name="ticksFromTheDeadline">When the account is erased, counted from the refund deadline.</param>
    /// <param name="refunded">Whether the enrollment is owed the agreed price.</param>
    [Theory]
    [InlineData(0, true)]
    [InlineData(1, false)]
    public async Task WithdrawTheErasedAccount_IsRefundedAsAWithdrawalWouldBe(long ticksFromTheDeadline, bool refunded)
    {
        var (session, _) = Sessions.Published();
        var enrollment = await EnrollAsync(session);

        EnrollmentDomainService.WithdrawTheErasedAccount(
            session, enrollment, session.FirstScheduledStart!.Value.AddDays(-7).AddTicks(ticksFromTheDeadline)).ShouldBeSuccess();

        enrollment.WithdrawalRefundDue.Should().Be(refunded ? enrollment.AgreedPrice : null);
    }

    /// <summary>What an erased account is owed was decided the day it was erased, however late the fact arrives.</summary>
    [Fact]
    public async Task WithdrawTheErasedAccount_DeliveredLate_CountsFromTheErasure()
    {
        var (session, _) = Sessions.Published();
        var inTime = await EnrollAsync(session);
        var tooLate = await EnrollAsync(session);
        var deadline = session.FirstScheduledStart!.Value.AddDays(-7);
        var delivered = deadline.AddHours(3);

        EnrollmentDomainService.WithdrawTheErasedAccount(session, inTime, delivered, erasedAt: deadline).ShouldBeSuccess();
        EnrollmentDomainService.WithdrawTheErasedAccount(session, tooLate, delivered, erasedAt: deadline.AddTicks(1)).ShouldBeSuccess();

        inTime.WithdrawnAt.Should().Be(delivered);
        inTime.WithdrawalRefundDue.Should().Be(inTime.AgreedPrice);
        tooLate.WithdrawalRefundDue.Should().BeNull();
    }

    /// <summary>
    /// A participant told that changing session keeps their refund is refused once it no longer does, with both
    /// sessions as they were. Told of none, they change session and lose it.
    /// </summary>
    [Fact]
    public async Task Transfer_ExpectingToKeepARefundNoLongerDue_IsRefused()
    {
        var source = Starting(23);
        var destination = Starting(60, source.TrainingId);
        var original = await EnrollAsync(source);
        var deadline = source.FirstScheduledStart!.Value.AddDays(-7);
        original.ClearDomainEvents();

        (await TransferAsync(source, original, destination, deadline.AddTicks(1), refundExpected: true))
            .ShouldContainError(EnrollmentErrorCodes.RefundNoLongerDue);

        original.Status.Should().Be(EnrollmentStatus.Confirmed);
        original.OutgoingTransferId.Should().BeNull();
        original.DomainEvents.Should().BeEmpty();
        source.Occupancy.Total.Should().Be(1);
        destination.Occupancy.Total.Should().Be(0);
        (await TransferAsync(source, original, destination, deadline.AddTicks(1)))
            .ShouldBeSuccess().RefundLostByTransfer.Should().BeTrue();
    }

    /// <summary>By the refund deadline, that instant included, the promise that a transfer keeps the refund holds.</summary>
    [Fact]
    public async Task Transfer_ExpectingToKeepARefundStillDue_KeepsIt()
    {
        var source = Starting(23);
        var destination = Starting(60, source.TrainingId);
        var original = await EnrollAsync(source);

        (await TransferAsync(source, original, destination, source.FirstScheduledStart!.Value.AddDays(-7), refundExpected: true))
            .ShouldBeSuccess().RefundLostByTransfer.Should().BeFalse();
    }

    /// <summary>
    /// A refund lost by a transfer made too late stays lost, even when every class of the new session loses its
    /// date afterward. A participant who never changed session is refunded then.
    /// </summary>
    [Fact]
    public async Task Withdraw_AfterALateTransfer_WhileEveryClassAwaitsANewDate_RefundsNothing()
    {
        var source = Starting(23);
        var (destination, calendar) = Sessions.ReadyDraft(training: source.TrainingId, schedule: Moments.ScheduleIn(60));
        destination.PublishOnOffer(calendar, Moments.Now).ShouldBeSuccess();
        var original = await EnrollAsync(source);
        var neighbor = await EnrollAsync(destination);
        var held = (await TransferAsync(source, original, destination, Moments.Now.AddDays(17))).ShouldBeSuccess();
        var eve = destination.FirstScheduledStart!.Value.AddDays(-1);
        TrainingSessionPlanningDomainService.PostponeWithoutDate(destination, calendar, destination.OnlyOccurrenceId(), eve).ShouldBeSuccess();

        EnrollmentDomainService.Withdraw(destination, held, eve).ShouldBeSuccess();
        EnrollmentDomainService.Withdraw(destination, neighbor, eve).ShouldBeSuccess();

        held.WithdrawalRefundDue.Should().BeNull();
        neighbor.WithdrawalRefundDue.Should().Be(neighbor.AgreedPrice);
    }

    /// <summary>
    /// A transfer refunds nothing for the seat left. Made by the refund deadline of that session, it
    /// leaves the next one refunded; made after it, a withdrawal from the next one never is, even
    /// through a second transfer made in time.
    /// </summary>
    /// <param name="ticksFromTheDeadline">When the first transfer is made, counted from the refund deadline.</param>
    /// <param name="refunded">Whether a later withdrawal is still refunded.</param>
    [Theory]
    [InlineData(-TimeSpan.TicksPerDay, true)]
    [InlineData(0, true)]
    [InlineData(1, false)]
    public async Task Transfer_RefundsNothing_AndMadeTooLateLosesTheRefundForGood(long ticksFromTheDeadline, bool refunded)
    {
        var first = Starting(23);
        var second = Starting(60, first.TrainingId);
        var third = Starting(91, first.TrainingId);
        var original = await EnrollAsync(first);
        var transferredAt = first.FirstScheduledStart!.Value.AddDays(-7).AddTicks(ticksFromTheDeadline);

        var next = (await TransferAsync(first, original, second, transferredAt)).ShouldBeSuccess();
        var last = (await TransferAsync(second, next, third, transferredAt.AddDays(1))).ShouldBeSuccess();
        var result = EnrollmentDomainService.Withdraw(third, last, transferredAt.AddDays(2), refundExpected: true);

        original.WithdrawalRefundDue.Should().BeNull();
        next.WithdrawalRefundDue.Should().BeNull();
        new[] { original, next, last }.Select(enrollment => enrollment.RefundLostByTransfer)
            .Should().Equal(false, !refunded, !refunded);
        if (refunded)
        {
            result.ShouldBeSuccess();
            last.WithdrawalRefundDue.Should().Be(last.AgreedPrice);
        }
        else
        {
            result.ShouldContainError(EnrollmentErrorCodes.RefundNoLongerDue);
            EnrollmentDomainService.Withdraw(third, last, transferredAt.AddDays(2)).ShouldBeSuccess();
            last.WithdrawalRefundDue.Should().BeNull();
        }
    }

    // Enrollment closes in twenty days, so a session that starts in 23 takes a transfer past its refund deadline.
    private static TrainingSession Starting(int days, TrainingId? training = null)
    {
        var (session, calendar) = Sessions.ReadyDraft(training: training, schedule: Moments.ScheduleIn(days));
        session.PublishOnOffer(calendar, Moments.Now).ShouldBeSuccess();
        return session;
    }

    private static async Task<Enrollment> EnrollAsync(TrainingSession session)
        => (await EnrollmentDomainService.EnrollAsync(session, EnrollmentId.Generate(), UserId.Generate(), null,
            DeliveryChoice.Onsite, new ParticipantVerifications(), new EnrollmentQuestions(), Moments.Now)).ShouldBeSuccess();

    private static Task<Result<Enrollment>> TransferAsync(
        TrainingSession source, Enrollment original, TrainingSession destination, DateTimeOffset now, bool refundExpected = false)
        => EnrollmentDomainService.EnrollAsync(destination, EnrollmentId.Generate(), original.Participant, null,
            DeliveryChoice.Onsite, new ParticipantVerifications(), new EnrollmentQuestions(), now,
            transferFrom: (source, original), refundExpected: refundExpected);
}
