using AwesomeAssertions;
using TrainingHub.Shared.Common.Errors;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.AttendanceSheetAggregate;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.TrainerCalendarAggregate;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.TrainingSessionAggregate;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.TrainingSessionAggregate.DomainEvents;
using TrainingHub.Shared.Scheduling.Domain.Tests.Helpers;
using Xunit;

namespace TrainingHub.Shared.Scheduling.Domain.Tests.Aggregates.TrainingSessionAggregate;

/// <summary>Temporary assignments, consent, the first start and a single postponement (ADR 0179).</summary>
public sealed class TrainerReplacementTests
{
    private readonly TrainerCalendar _candidate = TrainerCalendar.OpenFor(TrainerId.Generate());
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
        TrainingSessionPlanningDomainService.AnswerReplacement(session, initial, id, true, true, calendars, now)
            .ShouldContainError(ErrorCodes.NotFound);
        TrainingSessionPlanningDomainService.AnswerReplacement(session, _candidate, id, true, true, calendars, now).ShouldBeSuccess();

        initial.Commitments.Single().TrainingOccurrenceId.Should().Be(first.Id);
        _candidate.Commitments.Single().TrainingOccurrenceId.Should().Be(last.Id);
        AttendanceSheet.Open(session, first.Id, [], now).ShouldBeSuccess().TrainerId.Should().Be(initial.Id);
        AttendanceSheet.Open(session, last.Id, [], last.Schedule.StartsAt).ShouldBeSuccess().TrainerId.Should().Be(_candidate.Id);
        TrainingSessionPlanningDomainService.AnswerReplacement(session, _candidate, id, true, true, calendars, now)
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
            new Dictionary<TrainerId, TrainerCalendar> { [initial.Id] = initial }, Moments.Now).ShouldBeSuccess();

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
            true, true, calendars, start).ShouldBeSuccess();
        session.ExpireReplacements(start).ShouldBeSuccess();
        session.ExpireReplacements(start.AddMinutes(1)).ShouldBeSuccess();

        slot.PostponedAt.Should().Be(start);
        slot.Schedule.StartsAt.Should().Be(start);
        session.DomainEvents.OfType<TrainerReplacementChangedDomainEvent>().Should().ContainSingle(item => item.Outcome.Name == "Postponed");
        AttendanceSheet.Open(session, slot.Id, [], start).ShouldBeFailure();
        TrainingSessionPlanningDomainService.ProposeReplacement(session, _candidate, _requester, [slot.Id], start)
            .ShouldContainError(TrainingSessionErrorCodes.InvalidReplacement);
        var future = Moments.ScheduleIn(31);
        TrainingSessionPlanningDomainService.ProposeReplacement(session, _candidate, _requester, [slot.Id], start, future).ShouldBeSuccess();
        slot.Schedule.StartsAt.Should().Be(start);
        TrainingSessionPlanningDomainService.AnswerReplacement(session, _candidate, session.Replacements.Last().Id,
            true, true, calendars, start).ShouldBeSuccess();
        slot.Schedule.Should().Be(future);
        slot.NeedsReplacement.Should().BeFalse();
        _candidate.Commitments.Single().Schedule.Should().Be(future);
    }
}
