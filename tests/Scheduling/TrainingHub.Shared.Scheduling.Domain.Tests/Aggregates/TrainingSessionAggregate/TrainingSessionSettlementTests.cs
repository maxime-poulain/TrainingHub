using AwesomeAssertions;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.TrainingSessionAggregate;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.TrainingSessionAggregate.ValueObjects;
using TrainingHub.Shared.Scheduling.Domain.Tests.Helpers;
using Xunit;

namespace TrainingHub.Shared.Scheduling.Domain.Tests.Aggregates.TrainingSessionAggregate;

/// <summary>
/// Behavior covered for holding a <c>TrainingSession</c> to its minimum of participants once its
/// enrollment has closed (ADR 0121).
/// </summary>
/// <remarks>
/// The sessions built by <see cref="Sessions"/> close their enrollment twenty days after
/// <see cref="Moments.Now"/>, ask for two participants, and take place in thirty days.
/// </remarks>
public sealed class TrainingSessionSettlementTests
{
    private static readonly DateTimeOffset AfterTheClose = Moments.Now.AddDays(21);

    /// <summary>
    /// Settle enrollment, while the enrollment is still open, leaves the session as it is.
    /// </summary>
    [Fact]
    public void SettleEnrollment_WhileTheEnrollmentIsOpen_LeavesTheSessionAsItIs()
    {
        var (session, calendar) = Sessions.Published();

        TrainingSessionPlanningDomainService.SettleEnrollment(session, calendar, Moments.Now).ShouldBeSuccess();

        session.Status.Should().Be(TrainingSessionStatus.Published);
        session.EnrollmentSettled.Should().BeFalse("nothing is due before the enrollment closes");
    }

    /// <summary>
    /// Settle enrollment, below the minimum once closed, cancels the session and frees the calendar.
    /// </summary>
    [Fact]
    public void SettleEnrollment_BelowTheMinimumOnceClosed_CancelsTheSessionAndFreesTheCalendar()
    {
        var (session, calendar) = Sessions.WithAnEnrollment();

        TrainingSessionPlanningDomainService.SettleEnrollment(session, calendar, AfterTheClose).ShouldBeSuccess();

        session.Status.Should().Be(TrainingSessionStatus.Canceled, "one participant is below a minimum of two");
        session.EnrollmentSettled.Should().BeTrue();
        calendar.Commitments.Should().BeEmpty();
    }

    /// <summary>
    /// Settle enrollment, at the minimum once closed, confirms the session and keeps its hours.
    /// </summary>
    [Fact]
    public void SettleEnrollment_AtTheMinimumOnceClosed_ConfirmsTheSession()
    {
        var (session, calendar) = Sessions.WithAnEnrollment();
        session.ReserveSeat(DeliveryChoice.Onsite, Moments.Now).ShouldBeSuccess();

        TrainingSessionPlanningDomainService.SettleEnrollment(session, calendar, AfterTheClose).ShouldBeSuccess();

        session.Status.Should().Be(TrainingSessionStatus.Published);
        session.EnrollmentSettled.Should().BeTrue();
        calendar.Commitments.Should().ContainSingle();
    }

    /// <summary>
    /// A confirmed session, is not canceled when a participant leaves after the close: it is judged
    /// once.
    /// </summary>
    [Fact]
    public void AConfirmedSession_IsNotCanceled_WhenAParticipantLeavesAfterTheClose()
    {
        var (session, calendar) = Sessions.WithAnEnrollment();
        session.ReserveSeat(DeliveryChoice.Onsite, Moments.Now).ShouldBeSuccess();
        TrainingSessionPlanningDomainService.SettleEnrollment(session, calendar, AfterTheClose).ShouldBeSuccess();
        session.ReleaseSeat(DeliveryChoice.Onsite, [], AfterTheClose.AddSeconds(1)).ShouldBeSuccess();

        TrainingSessionPlanningDomainService.SettleEnrollment(session, calendar, AfterTheClose.AddDays(1)).ShouldBeSuccess();

        session.Status.Should().Be(TrainingSessionStatus.Published);
    }

    /// <summary>
    /// Settle enrollment, a session kept for its participants, holds it to the same minimum.
    /// </summary>
    [Fact]
    public void SettleEnrollment_ASessionKeptForItsParticipants_HoldsItToTheSameMinimum()
    {
        var (session, calendar) = Sessions.WithAnEnrollment();
        TrainingSessionPlanningDomainService.WithdrawTraining(session, calendar, TrainingWithdrawal.Reversible, Moments.Now)
            .ShouldBeSuccess();

        TrainingSessionPlanningDomainService.SettleEnrollment(session, calendar, AfterTheClose).ShouldBeSuccess();

        session.Status.Should().Be(TrainingSessionStatus.Canceled);
    }

    /// <summary>
    /// Settle enrollment, a session already over, settles it without canceling what took place.
    /// </summary>
    [Fact]
    public void SettleEnrollment_ASessionAlreadyOver_SettlesItWithoutCanceling()
    {
        var (session, calendar) = Sessions.Published();

        TrainingSessionPlanningDomainService.SettleEnrollment(session, calendar, Moments.Now.AddDays(60)).ShouldBeSuccess();

        session.Status.Should().Be(TrainingSessionStatus.Published);
        session.EnrollmentSettled.Should().BeTrue("an outage long enough to miss the close must not leave it due for ever");
    }

    /// <summary>
    /// Settle enrollment, a session below its minimum whose first occurrence has started, settles it
    /// without canceling: a session under way is finished rather than cut short (ADR 0123).
    /// </summary>
    [Fact]
    public void SettleEnrollment_ASessionUnderWayBelowItsMinimum_SettlesItWithoutCanceling()
    {
        var (session, calendar) = Sessions.ReadyDraft();
        TrainingSessionPlanningDomainService.PlanOccurrence(
                session, calendar, TrainingOccurrenceId.Generate(), Moments.ScheduleIn(days: 31), Moments.Now)
            .ShouldBeSuccess();
        session.PublishOnOffer(calendar, Moments.Now).ShouldBeSuccess();
        var duringTheFirstDay = Moments.Now.AddDays(30).AddHours(1);

        TrainingSessionPlanningDomainService.SettleEnrollment(session, calendar, duringTheFirstDay).ShouldBeSuccess();

        session.Status.Should().Be(TrainingSessionStatus.Published, "its first day took place, and the rest follows");
        session.EnrollmentSettled.Should().BeTrue();
        session.Cancellation.Should().BeNull();
        calendar.Commitments.Should().HaveCount(2, "the session still takes place, so its trainer keeps its hours");
    }

    /// <summary>
    /// Settle enrollment, a draft, leaves it as it is.
    /// </summary>
    [Fact]
    public void SettleEnrollment_ADraft_LeavesItAsItIs()
    {
        var (session, calendar) = Sessions.ReadyDraft();

        TrainingSessionPlanningDomainService.SettleEnrollment(session, calendar, AfterTheClose).ShouldBeSuccess();

        session.Status.Should().Be(TrainingSessionStatus.Draft);
        session.EnrollmentSettled.Should().BeFalse();
    }
}
