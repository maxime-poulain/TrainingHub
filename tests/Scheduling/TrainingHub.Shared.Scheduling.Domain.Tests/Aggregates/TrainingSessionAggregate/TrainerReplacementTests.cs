using AwesomeAssertions;
using TrainingHub.Shared.Common.Errors;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.AttendanceSheetAggregate;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.EnrollmentAggregate.ValueObjects;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.TrainerCalendarAggregate;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.TrainingSessionAggregate;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.TrainingSessionAggregate.DomainEvents;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.TrainingSessionAggregate.ValueObjects;
using TrainingHub.Shared.Scheduling.Domain.Tests.Helpers;
using Xunit;

namespace TrainingHub.Shared.Scheduling.Domain.Tests.Aggregates.TrainingSessionAggregate;

/// <summary>Temporary assignments, consent, the first start and a single postponement (ADR 0183).</summary>
public sealed class TrainerReplacementTests
{
    private readonly TrainerCalendar _candidate = TrainerCalendar.OpenFor(TrainerId.Generate());
    private readonly UserId _account = UserId.Generate();
    private readonly UserId _requester = UserId.Generate();

    /// <summary>Consent transfers only the requested appointment and its attendance rights.</summary>
    [Fact]
    public void Acceptance_DuringSession_LeavesEarlierTeachingWithItsTrainer()
    {
        var (session, initial) = Sessions.PublishedOverTwoDays();
        var first = session.Occurrences.MinBy(item => item.Schedule.StartsAt)!;
        var last = session.Occurrences.MaxBy(item => item.Schedule.StartsAt)!;
        var now = first.Schedule.EndsAt;

        TrainingSessionPlanningDomainService.ProposeReplacement(session, _candidate, _requester, [first.Id], now)
            .ShouldContainError(TrainingSessionErrorCodes.InvalidReplacement);
        TrainingSessionPlanningDomainService.ProposeReplacement(session, _candidate, _requester, [last.Id], now).ShouldBeSuccess();
        initial.Commitments.Should().HaveCount(2);
        _candidate.Commitments.Should().BeEmpty();
        last.ReplacementTrainerId.Should().BeNull();
        var id = session.Replacements.Single().Id;
        var calendars = new Dictionary<TrainerId, TrainerCalendar> { [initial.Id] = initial };
        TrainingSessionPlanningDomainService.AnswerReplacement(session, initial, id, true, true, calendars, now, _account)
            .ShouldContainError(ErrorCodes.NotFound);
        TrainingSessionPlanningDomainService.AnswerReplacement(session, _candidate, id, true, true, calendars, now, _account).ShouldBeSuccess();

        initial.Commitments.Single().TrainingOccurrenceId.Should().Be(first.Id);
        _candidate.Commitments.Single().TrainingOccurrenceId.Should().Be(last.Id);
        AttendanceSheet.Open(session, first.Id, [], now).ShouldBeSuccess().TrainerId.Should().Be(initial.Id);
        AttendanceSheet.Open(session, last.Id, [], last.Schedule.StartsAt).ShouldBeSuccess().TrainerId.Should().Be(_candidate.Id);
        TrainingSessionPlanningDomainService.AnswerReplacement(session, _candidate, id, true, true, calendars, now, _account)
            .ShouldContainError(ErrorCodes.ConcurrencyConflict);
    }

    /// <summary>Acceptance is atomic across the whole selection, even if a colleague has since become busy.</summary>
    [Theory]
    [InlineData(true, true, false, "Accepted")]
    [InlineData(false, true, false, "Declined")]
    [InlineData(true, false, false, "Unavailable")]
    [InlineData(true, true, true, "Unavailable")]
    public void Answer_RechecksEveryOccurrenceBeforeTransfer(bool accept, bool eligible, bool busy, string outcome)
    {
        var (session, initial) = Sessions.PublishedOverTwoDays();
        var ids = session.Occurrences.Select(item => item.Id).ToArray();
        TrainingSessionPlanningDomainService.ProposeReplacement(session, _candidate, _requester, ids, Moments.Now).ShouldBeSuccess();
        TrainingSessionPlanningDomainService.ProposeReplacement(session, _candidate, _requester, ids, Moments.Now)
            .ShouldContainError(ErrorCodes.ConcurrencyConflict);
        if (busy)
        {
            var other = Sessions.DraftFor(_candidate);
            TrainingSessionPlanningDomainService.PlanOccurrence(other.Session, _candidate, TrainingOccurrenceId.Generate(),
                session.Occurrences.Last().Schedule, Moments.Now).ShouldBeSuccess();
        }

        var proposal = session.Replacements.Single();
        TrainingSessionPlanningDomainService.AnswerReplacement(session, _candidate, proposal.Id, accept, eligible,
            new Dictionary<TrainerId, TrainerCalendar> { [initial.Id] = initial }, Moments.Now, _account).ShouldBeSuccess();

        proposal.Outcome.Should().Be(outcome);
        var transferred = outcome == TrainerReplacement.Accepted;
        initial.Commitments.Should().HaveCount(transferred ? 0 : 2);
        _candidate.Commitments.Where(item => item.TrainingSessionId == session.Id).Should().HaveCount(transferred ? 2 : 0);
        session.Occurrences.Should().OnlyContain(item => item.NeedsReplacement != transferred);
    }

    /// <summary>At the deadline no one may teach the old slot, which can later receive a new future date.</summary>
    [Fact]
    public void Deadline_PostponesOnceWithoutInventingADate_ThenAllowsAnAgreedFutureStart()
    {
        var (session, initial) = Sessions.Published();
        var slot = session.Occurrences.Single();
        var start = slot.Schedule.StartsAt;
        var calendars = new Dictionary<TrainerId, TrainerCalendar> { [initial.Id] = initial };
        TrainingSessionPlanningDomainService.ProposeReplacement(session, _candidate, _requester, [slot.Id], Moments.Now).ShouldBeSuccess();
        session.ExpireReplacements(start.AddTicks(-1)).ShouldBeSuccess();
        slot.PostponedAt.Should().BeNull();

        TrainingSessionPlanningDomainService.AnswerReplacement(session, _candidate, session.Replacements.Single().Id,
            true, true, calendars, start, _account).ShouldBeSuccess();
        session.ExpireReplacements(start).ShouldBeSuccess();
        session.ExpireReplacements(start.AddMinutes(1)).ShouldBeSuccess();

        slot.PostponedAt.Should().Be(start);
        slot.Schedule.StartsAt.Should().Be(start);
        session.DomainEvents.OfType<TrainerReplacementChangedDomainEvent>().Should()
            .ContainSingle(item => item.Outcome.Name == "Postponed" && item.TrainingOccurrenceId == slot.Id);
        AttendanceSheet.Open(session, slot.Id, [], start).ShouldBeFailure();
        TrainingSessionPlanningDomainService.ProposeReplacement(session, _candidate, _requester, [slot.Id], start)
            .ShouldContainError(TrainingSessionErrorCodes.InvalidReplacement);
        var future = Moments.ScheduleIn(31);
        TrainingSessionPlanningDomainService.ProposeReplacement(session, _candidate, _requester, [slot.Id], start, future).ShouldBeSuccess();
        slot.Schedule.StartsAt.Should().Be(start);
        TrainingSessionPlanningDomainService.AnswerReplacement(session, _candidate, session.Replacements.Last().Id,
            true, true, calendars, start, _account).ShouldBeSuccess();
        slot.Schedule.Should().Be(future);
        slot.NeedsReplacement.Should().BeFalse();
        _candidate.Commitments.Single().Schedule.Should().Be(future);
    }

    /// <summary>A suspended colleague cannot keep a later appointment or lose their earlier teaching record.</summary>
    [Fact]
    public void WithdrawSubstitute_AfterTheFirstStart_ReopensOnlyFutureDuties()
    {
        var (session, initial) = Sessions.PublishedOverTwoDays();
        var days = session.Occurrences.OrderBy(item => item.Schedule.StartsAt).ToArray();
        var calendars = new Dictionary<TrainerId, TrainerCalendar> { [initial.Id] = initial };
        TrainingSessionPlanningDomainService.ProposeReplacement(session, _candidate, _requester,
            [days[0].Id, days[1].Id], Moments.Now).ShouldBeSuccess();
        TrainingSessionPlanningDomainService.AnswerReplacement(session, _candidate, session.Replacements.Single().Id,
            true, true, calendars, Moments.Now, _account).ShouldBeSuccess();
        var now = days[0].Schedule.EndsAt;
        DisciplineAuthority.CanAct(session, _candidate.Id, now).Should().BeTrue();

        TrainingSessionPlanningDomainService.WithdrawSubstitute(session, _candidate, now).ShouldBeSuccess();
        TrainingSessionPlanningDomainService.WithdrawSubstitute(session, _candidate, now).ShouldBeSuccess();

        days[0].ReplacementTrainerId.Should().Be(_candidate.Id);
        days[0].NeedsReplacement.Should().BeFalse();
        days[1].ReplacementTrainerId.Should().BeNull();
        days[1].NeedsReplacement.Should().BeTrue();
        DisciplineAuthority.CanAct(session, _candidate.Id, now).Should().BeFalse();
        _candidate.Commitments.Single().TrainingOccurrenceId.Should().Be(days[0].Id);
        session.DomainEvents.OfType<TrainerReplacementChangedDomainEvent>().Should()
            .ContainSingle(item => item.Outcome.Name == "Unavailable" && item.TrainingOccurrenceId == days[1].Id);
        session.ExpireReplacements(days[1].Schedule.StartsAt).ShouldBeSuccess();
        days[1].PostponedAt.Should().Be(days[1].Schedule.StartsAt);
    }

    /// <summary>A pending invitation ends on suspension and another colleague may immediately accept.</summary>
    [Fact]
    public void WithdrawSubstitute_BeforeConsent_LeavesTheSlotOpenForANewInvitation()
    {
        var (session, initial) = Sessions.Published();
        var day = session.Occurrences.Single();
        TrainingSessionPlanningDomainService.ProposeReplacement(session, _candidate, _requester, [day.Id], Moments.Now)
            .ShouldBeSuccess();
        TrainingSessionPlanningDomainService.WithdrawSubstitute(session, _candidate, Moments.Now).ShouldBeSuccess();
        session.Replacements.Single().Outcome.Should().Be("Unavailable");
        initial.Commitments.Should().ContainSingle();
        var other = TrainerCalendar.OpenFor(TrainerId.Generate());
        TrainingSessionPlanningDomainService.ProposeReplacement(session, other, _requester, [day.Id], Moments.Now)
            .ShouldBeSuccess();
        TrainingSessionPlanningDomainService.AnswerReplacement(session, other, session.Replacements.Last().Id,
            true, true, new Dictionary<TrainerId, TrainerCalendar> { [initial.Id] = initial }, Moments.Now, UserId.Generate())
            .ShouldBeSuccess();
        day.ReplacementTrainerId.Should().Be(other.Id);
    }

    /// <summary>An explicitly uncovered day has no teaching. This is stronger evidence than a missing sheet alone.</summary>
    [Fact]
    public void MissedStart_IsUndeliveredForCancellationAndExclusion()
    {
        var (session, calendar) = Sessions.Published();
        var slot = session.Occurrences.Single();
        var now = slot.Schedule.EndsAt;
        session.RequestReplacement([slot.Id], Moments.Now).ShouldBeSuccess();
        session.ExpireReplacements(now).ShouldBeSuccess();
        session.Complete([slot.Id]).ShouldBeSuccess();
        session.Status.Should().Be(TrainingSessionStatus.Published);
        var cancellation = Cancellations.ByTheTrainer(now);
        TrainingSessionPlanningDomainService.Cancel(session, calendar, cancellation).ShouldBeSuccess();
        EnrollmentStatus.Canceled.RefundDue(Prices.Standard, now, session.Status, cancellation, [(slot, null)])
            .ShouldBeSuccess().AmountDue.Should().Be(Prices.Standard.AmountIncludingVat);
        EnrollmentStatus.Excluded.RefundDueOnExclusion(Prices.Standard, now, [(slot, null)])
            .ShouldBeSuccess().Should().Be(Prices.Standard.AmountIncludingVat);
    }

    /// <summary>Suspension cannot remove a new reservation when the principal agrees to return.</summary>
    [Fact]
    public void WithdrawSubstitute_WhilePrincipalIsInvited_KeepsTheirReservationOnConsent()
    {
        var (session, initial) = Sessions.Published();
        var day = session.Occurrences.Single();
        var calendars = new Dictionary<TrainerId, TrainerCalendar> { [initial.Id] = initial };
        TrainingSessionPlanningDomainService.ProposeReplacement(session, _candidate, _requester, [day.Id], Moments.Now)
            .ShouldBeSuccess();
        TrainingSessionPlanningDomainService.AnswerReplacement(session, _candidate, session.Replacements.Single().Id,
            true, true, calendars, Moments.Now, _account).ShouldBeSuccess();

        TrainingSessionPlanningDomainService.ProposeReplacement(session, initial, _requester, [day.Id], Moments.Now)
            .ShouldBeSuccess();
        TrainingSessionPlanningDomainService.WithdrawSubstitute(session, _candidate, Moments.Now).ShouldBeSuccess();
        TrainingSessionPlanningDomainService.AnswerReplacement(session, initial, session.Replacements.Last().Id,
            true, true, calendars, Moments.Now, UserId.Generate()).ShouldBeSuccess();

        day.NeedsReplacement.Should().BeFalse();
        day.ReplacementTrainerId.Should().BeNull();
        initial.Commitments.Single().TrainingOccurrenceId.Should().Be(day.Id);
        _candidate.Commitments.Should().BeEmpty();
    }
}
