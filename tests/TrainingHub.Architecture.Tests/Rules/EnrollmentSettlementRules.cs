using AwesomeAssertions;
using TrainingHub.Architecture.Tests.Framework;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.TrainingSessionAggregate;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.TrainingSessionAggregate.ValueObjects;
using TrainingHub.Shared.Scheduling.Domain.Tests.Helpers;
using Xunit;

namespace TrainingHub.Architecture.Tests.Rules;

/// <summary>
/// What the settlement of an enrollment may do to a session that has already begun.
/// </summary>
/// <remarks>
/// The settlement judges a session when its enrollment closes, which is no later than its first
/// occurrence starts (ADR 0121). The close may coincide with the start. In that case the
/// decision is the business's, not the worker's: a session that has begun is finished rather than
/// cut short (ADR 0123). The rule asks the domain itself, because the decision lives there and
/// nowhere else — a structural rule could only check where it is written, not what it says.
/// </remarks>
public sealed class EnrollmentSettlementRules
{
    /// <summary>
    /// No session under way, is canceled for its minimum.
    /// </summary>
    [Fact]
    [ArchitectureRule("0123",
        "a session whose first occurrence has started is settled without being canceled for its minimum")]
    public void NoSessionUnderWay_IsCanceledForItsMinimum()
    {
        var (session, calendar) = Sessions.Published();
        var duringItsFirstOccurrence = session.Occurrences.Single().Schedule.StartsAt.AddHours(1);

        TrainingSessionPlanningDomainService.SettleEnrollment(session, calendar, duringItsFirstOccurrence)
            .ShouldBeSuccess();

        session.Status.Should().Be(TrainingSessionStatus.Published,
            "nobody enrolled and two were needed, yet its first occurrence has begun: it is finished, not cut short (ADR 0123)");
        session.EnrollmentSettled.Should().BeTrue("the session is judged once, even late");
    }

    /// <summary>Releasing the last seat never makes a session disposable again.</summary>
    [Fact]
    [ArchitectureRule("0165", "a session with enrollment history cannot return to draft")]
    public void AWithdrawalCannotMakeASessionDisposable()
    {
        var (session, _) = Sessions.Published();
        session.EnrollmentPeriod!.HasOpenedAt(Moments.Now).Should().BeTrue();
        session.HasEverHadAnEnrollment.Should().BeFalse();

        session.ReserveSeat(DeliveryChoice.Onsite, Moments.Now).ShouldBeSuccess();
        session.HasEverHadAnEnrollment.Should().BeTrue();
        session.ReleaseSeat(DeliveryChoice.Onsite, [], Moments.Now).ShouldBeSuccess();

        session.Occupancy.Total.Should().Be(0);
        session.HasEverHadAnEnrollment.Should().BeTrue();
        session.ChangePrice(Price.Create(500m, 21).ShouldBeSuccess()).ShouldContainError(TrainingSessionErrorCodes.PriceFrozen);
        session.Price.Should().Be(Prices.Standard);
        session.Unpublish(Moments.Now).ShouldContainError(TrainingSessionErrorCodes.EnrollmentHasBegun);
        session.Status.Should().Be(TrainingSessionStatus.Published);
    }

    /// <summary>Even an empty session settled at its start cannot take that verdict into a new draft.</summary>
    [Fact]
    [ArchitectureRule("0161", "a settled session that has begun cannot return to a draft")]
    public void NoSessionSettledAtItsStart_ReturnsToDraft()
    {
        var (session, calendar) = Sessions.ReadyDraft();
        var start = session.Occurrences.Single().Schedule.StartsAt;
        var period = EnrollmentPeriod.Create(Moments.Now, start).ShouldBeSuccess();
        session.ChangeEnrollmentPeriod(period, Moments.Now).ShouldBeSuccess();
        session.PublishOnOffer(calendar, Moments.Now).ShouldBeSuccess();
        TrainingSessionPlanningDomainService.SettleEnrollment(session, calendar, start).ShouldBeSuccess();

        session.Unpublish(start).ShouldContainError(TrainingSessionErrorCodes.AlreadyStarted);

        session.Status.Should().Be(TrainingSessionStatus.Published);
        session.EnrollmentSettled.Should().BeTrue();
        calendar.Commitments.Should().ContainSingle();
    }
}
