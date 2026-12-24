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

        TrainingSessionPlanningDomainService.RequestReturn(session, initial, _requester, day.Id, Moments.Now)
            .ShouldBeSuccess();
        TrainingSessionPlanningDomainService.WithdrawSubstitute(session, _candidate, Moments.Now).ShouldBeSuccess();
        TrainingSessionPlanningDomainService.AnswerReplacement(session, initial, session.Replacements.Last().Id,
            true, true, calendars, Moments.Now, UserId.Generate()).ShouldBeSuccess();

        day.NeedsReplacement.Should().BeFalse();
        day.ReplacementTrainerId.Should().BeNull();
        initial.Commitments.Single().TrainingOccurrenceId.Should().Be(day.Id);
        _candidate.Commitments.Should().BeEmpty();
    }

    /// <summary>
    /// SES-35, AC-SES-19. A request nobody will answer any more leaves the return to draft open. The
    /// class is its trainer's again, so the session published again is not postponed for want of a colleague.
    /// </summary>
    [Theory]
    [InlineData("Declined", "Declined")]
    [InlineData("ReportedThenDeclined", "Declined")]
    [InlineData("Unavailable", "Unavailable")]
    [InlineData("Suspended", "Unavailable")]
    [InlineData("ExpiredByTheWorker", "Expired")]
    [InlineData("ExpiredBeforeTheWorker", "Expired")]
    public void Unpublish_AfterAnEndedRequest_GivesTheClassBackToItsTrainer(string end, string outcome)
    {
        var (session, initial) = Sessions.Published();
        var day = session.Occurrences.Single();
        var start = day.Schedule.StartsAt;
        var now = AskAndEnd(session, initial, day, end);

        session.Unpublish(now).ShouldBeSuccess();

        session.Status.Should().Be(TrainingSessionStatus.Draft);
        session.Replacements.Single().Outcome.Should().Be(outcome);
        day.NeedsReplacement.Should().BeFalse();
        day.ReplacementTrainerId.Should().BeNull();
        initial.Commitments.Single().TrainingOccurrenceId.Should().Be(day.Id);
        session.PublishOnOffer(initial, now).ShouldBeSuccess();
        session.ExpireReplacements(start).ShouldBeSuccess();
        day.PostponedAt.Should().BeNull();
        AttendanceSheet.Open(session, day.Id, [], start).ShouldBeSuccess().TrainerId.Should().Be(initial.Id);
    }

    /// <summary>
    /// The worker reads no draft, so the return to draft settles a late request itself: the requester is
    /// told once, of the same request and the same time as the worker would have said.
    /// </summary>
    [Fact]
    public void Unpublish_WithALateRequest_SettlesItOnceAsTheWorkerWould()
    {
        var (session, initial) = Sessions.Published();
        var now = AskAndEnd(session, initial, session.Occurrences.Single(), "ExpiredBeforeTheWorker");
        var request = session.Replacements.Single();
        session.ClearDomainEvents();

        session.Unpublish(now).ShouldBeSuccess();
        session.ExpireReplacements(now.AddMinutes(1)).ShouldBeSuccess();

        request.AnsweredAt.Should().Be(now);
        session.DomainEvents.Should().ContainSingle().Which.Should().Be(new TrainerReplacementChangedDomainEvent(
            session.Id, session.TrainingId, request.Id, _candidate.Id, initial.Id, _requester,
            ReplacementOutcome.Expired, request.ProposedSchedule!));
        TrainingSessionPlanningDomainService.AnswerReplacement(session, _candidate, request.Id, true, true,
                new Dictionary<TrainerId, TrainerCalendar> { [initial.Id] = initial }, now, _account)
            .ShouldContainError(ErrorCodes.ConcurrencyConflict);
        _candidate.Commitments.Should().BeEmpty();
    }

    /// <summary>
    /// SES-35, SES-16. An ended request no longer freezes the schedule, and the class still seeks its
    /// trainer while the others change.
    /// </summary>
    [Theory]
    [InlineData("Declined")]
    [InlineData("ReportedThenDeclined")]
    [InlineData("Unavailable")]
    [InlineData("Suspended")]
    [InlineData("ExpiredByTheWorker")]
    [InlineData("ExpiredBeforeTheWorker")]
    public void Schedule_AfterAnEndedRequest_IsRewrittenFreely(string end)
    {
        var (session, initial) = Sessions.PublishedOverTwoDays();
        var days = session.Occurrences.OrderBy(item => item.Schedule.StartsAt).ToArray();
        var now = AskAndEnd(session, initial, days[0], end);

        TrainingSessionPlanningDomainService.PlanOccurrence(session, initial, TrainingOccurrenceId.Generate(),
            Moments.ScheduleIn(32), now).ShouldBeSuccess();
        TrainingSessionPlanningDomainService.AddOccurrences(session, initial,
            [OccurrenceSchedule.Create(Moments.Now.AddDays(33), Moments.Now.AddDays(33).AddHours(3))], now).ShouldBeSuccess();
        days[0].NeedsReplacement.Should().BeTrue();
        TrainingSessionPlanningDomainService.ChangeOccurrenceSchedule(session, initial, days[0].Id, Moments.ScheduleIn(36), now)
            .ShouldBeSuccess();
        TrainingSessionPlanningDomainService.RemoveOccurrence(session, initial, days[1].Id, now).ShouldBeSuccess();

        session.Occurrences.Select(item => item.Schedule).Should().BeEquivalentTo(
            [Moments.ScheduleIn(32), Moments.ScheduleIn(33), Moments.ScheduleIn(36)]);
        initial.Commitments.Select(item => item.Schedule).Should().BeEquivalentTo(session.Occurrences.Select(item => item.Schedule));
    }

    /// <summary>
    /// SES-35. A trainer who gives a class another time once its request has ended is to teach it. Its new
    /// start passes without a postponement, and nobody may take up the late request any more.
    /// </summary>
    [Theory]
    [InlineData("Declined", "Declined")]
    [InlineData("ReportedThenDeclined", "Declined")]
    [InlineData("Unavailable", "Unavailable")]
    [InlineData("Suspended", "Unavailable")]
    [InlineData("ExpiredByTheWorker", "Expired")]
    [InlineData("ExpiredBeforeTheWorker", "Expired")]
    public void ChangeOccurrenceSchedule_AfterAnEndedRequest_GivesTheClassBackToItsTrainer(string end, string outcome)
    {
        var (session, initial) = Sessions.Published();
        var day = session.Occurrences.Single();
        var moved = Moments.ScheduleIn(36);
        var now = AskAndEnd(session, initial, day, end);
        session.ClearDomainEvents();

        TrainingSessionPlanningDomainService.ChangeOccurrenceSchedule(session, initial, day.Id, moved, now).ShouldBeSuccess();

        day.NeedsReplacement.Should().BeFalse();
        day.ReplacementTrainerId.Should().BeNull();
        initial.Commitments.Single().Schedule.Should().Be(moved);
        session.Replacements.Single().Outcome.Should().Be(outcome);
        session.DomainEvents.OfType<TrainerReplacementChangedDomainEvent>().Select(fact => fact.Outcome).Should()
            .Equal(end == "ExpiredBeforeTheWorker" ? [ReplacementOutcome.Expired] : []);
        session.ExpireReplacements(moved.StartsAt).ShouldBeSuccess();
        day.PostponedAt.Should().BeNull();
        AttendanceSheet.Open(session, day.Id, [], moved.StartsAt).ShouldBeSuccess().TrainerId.Should().Be(initial.Id);
    }

    /// <summary>SES-35. Only a new time gives the class back: neither the time it already had nor a move of another class does.</summary>
    [Theory]
    [InlineData("Declined")]
    [InlineData("ExpiredBeforeTheWorker")]
    public void ChangeOccurrenceSchedule_ToTheSameTimeOrOfAnotherClass_KeepsTheSearch(string end)
    {
        var (session, initial) = Sessions.PublishedOverTwoDays();
        var days = session.Occurrences.OrderBy(item => item.Schedule.StartsAt).ToArray();
        var now = AskAndEnd(session, initial, days[0], end);
        var outcome = session.Replacements.Single().Outcome;
        session.ClearDomainEvents();

        TrainingSessionPlanningDomainService.ChangeOccurrenceSchedule(session, initial, days[0].Id, days[0].Schedule, now)
            .ShouldBeSuccess();
        TrainingSessionPlanningDomainService.ChangeOccurrenceSchedule(session, initial, days[1].Id, Moments.ScheduleIn(36), now)
            .ShouldBeSuccess();

        days[0].NeedsReplacement.Should().BeTrue();
        session.Replacements.Single().Outcome.Should().Be(outcome);
        session.DomainEvents.Should().BeEmpty();
    }

    /// <summary>SES-35. A new time the trainer's calendar refuses leaves the class, its search and the late request as they were.</summary>
    [Theory]
    [InlineData("Declined")]
    [InlineData("ExpiredBeforeTheWorker")]
    public void ChangeOccurrenceSchedule_RefusedByTheCalendar_KeepsTheSearch(string end)
    {
        var (session, initial) = Sessions.Published();
        var day = session.Occurrences.Single();
        var schedule = day.Schedule;
        var now = AskAndEnd(session, initial, day, end);
        var outcome = session.Replacements.Single().Outcome;
        var other = Sessions.DraftFor(initial).Session;
        TrainingSessionPlanningDomainService.PlanOccurrence(other, initial, TrainingOccurrenceId.Generate(), Moments.ScheduleIn(36), now)
            .ShouldBeSuccess();
        session.ClearDomainEvents();

        TrainingSessionPlanningDomainService.ChangeOccurrenceSchedule(session, initial, day.Id, Moments.ScheduleIn(36), now)
            .ShouldContainError(TrainerCalendarErrorCodes.Overlap);

        day.Schedule.Should().Be(schedule);
        day.NeedsReplacement.Should().BeTrue();
        initial.Commitments.Single(item => item.TrainingOccurrenceId == day.Id).Schedule.Should().Be(schedule);
        session.Replacements.Single().Outcome.Should().Be(outcome);
        session.DomainEvents.Should().BeEmpty();
    }

    /// <summary>SES-35. An ended request no longer freezes the mode or the place, and the class still seeks its trainer.</summary>
    [Theory]
    [InlineData("Declined")]
    [InlineData("Unavailable")]
    [InlineData("ExpiredByTheWorker")]
    [InlineData("ExpiredBeforeTheWorker")]
    public void ChangeDelivery_AfterAnEndedRequest_ChangesTheModeAndThePlace(string end)
    {
        var (session, initial) = Sessions.Published();
        var now = AskAndEnd(session, initial, session.Occurrences.Single(), end);

        TrainingSessionPlanningDomainService.ChangeDelivery(session, initial, Deliveries.Remote(), now).ShouldBeSuccess();

        session.Delivery.Should().Be(Deliveries.Remote());
        session.Occurrences.Single().NeedsReplacement.Should().BeTrue();
    }

    /// <summary>The class seeking a trainer can itself be taken out once the request has ended.</summary>
    [Theory]
    [InlineData("Declined")]
    [InlineData("ExpiredBeforeTheWorker")]
    public void RemoveOccurrence_AfterItsRequestEnded_TakesItOut(string end)
    {
        var (session, initial) = Sessions.PublishedOverTwoDays();
        var days = session.Occurrences.OrderBy(item => item.Schedule.StartsAt).ToArray();
        var now = AskAndEnd(session, initial, days[0], end);

        TrainingSessionPlanningDomainService.RemoveOccurrence(session, initial, days[0].Id, now).ShouldBeSuccess();
        session.ExpireReplacements(now).ShouldBeSuccess();

        session.Occurrences.Should().ContainSingle().Which.Should().Be(days[1]);
        initial.Commitments.Single().TrainingOccurrenceId.Should().Be(days[1].Id);
    }

    /// <summary>
    /// SES-35, AC-SES-19. What is still being arranged holds the session as it stands, up to the last
    /// instant a colleague may answer.
    /// </summary>
    [Theory]
    [InlineData("Pending")]
    [InlineData("Accepted")]
    [InlineData("SubstituteWithdrawn")]
    [InlineData("Postponed")]
    [InlineData("MissedStart")]
    [InlineData("AbsenceReported")]
    public void LiveArrangement_BlocksTheReturnToDraftTheScheduleAndThePlace(string situation)
    {
        var (session, initial) = Sessions.PublishedOverTwoDays();
        var days = session.Occurrences.OrderBy(item => item.Schedule.StartsAt).ToArray();
        var now = Arrange(session, initial, days[0], situation);
        var schedules = session.Occurrences.Select(item => item.Schedule).ToArray();
        var requests = session.Replacements.Select(item => item.Outcome).ToArray();
        var delivery = session.Delivery;
        var needed = days[0].NeedsReplacement;
        var commitments = initial.Commitments.Count;
        session.ClearDomainEvents();

        session.Unpublish(now).ShouldBeRefusedWith(TrainingSessionErrorCodes.InvalidReplacement,
            "A colleague was asked to teach at least one occurrence, or it still needs a trainer. This change is not possible for now.");
        TrainingSessionPlanningDomainService.PlanOccurrence(session, initial, TrainingOccurrenceId.Generate(),
            Moments.ScheduleIn(32), now).ShouldContainError(TrainingSessionErrorCodes.InvalidReplacement);
        TrainingSessionPlanningDomainService.ChangeOccurrenceSchedule(session, initial, days[1].Id, Moments.ScheduleIn(36), now)
            .ShouldContainError(TrainingSessionErrorCodes.InvalidReplacement);
        TrainingSessionPlanningDomainService.RemoveOccurrence(session, initial, days[1].Id, now)
            .ShouldContainError(TrainingSessionErrorCodes.InvalidReplacement);
        TrainingSessionPlanningDomainService.ChangeDelivery(session, initial, Deliveries.Remote(), now)
            .ShouldContainError(TrainingSessionErrorCodes.DeliveryFrozen);

        session.Status.Should().Be(TrainingSessionStatus.Published);
        session.Occurrences.Select(item => item.Schedule).Should().Equal(schedules);
        session.Replacements.Select(item => item.Outcome).Should().Equal(requests);
        session.Delivery.Should().Be(delivery);
        days[0].NeedsReplacement.Should().Be(needed);
        initial.Commitments.Should().HaveCount(commitments);
        session.DomainEvents.Should().BeEmpty();
    }

    /// <summary>
    /// The other causes stay. A refusal settles nothing: the late request waits for the worker and the
    /// class still seeks its trainer.
    /// </summary>
    [Theory]
    [InlineData("Enrollment")]
    [InlineData("Begun")]
    public void Unpublish_RefusedForAnotherReason_LeavesTheLateRequestAsItWas(string situation)
    {
        var (session, initial) = Sessions.PublishedOverTwoDays();
        var days = session.Occurrences.OrderBy(item => item.Schedule.StartsAt).ToArray();
        var now = AskAndEnd(session, initial, days[1], "ExpiredBeforeTheWorker");
        if (situation == "Enrollment")
        {
            session.ReserveSeat(DeliveryChoice.Onsite, now).ShouldBeSuccess();
        }
        else
        {
            now = days[0].Schedule.StartsAt;
        }

        session.ClearDomainEvents();

        session.Unpublish(now).ShouldContainError(situation == "Enrollment"
            ? TrainingSessionErrorCodes.HasParticipants
            : TrainingSessionErrorCodes.AlreadyStarted);
        TrainingSessionPlanningDomainService.ChangeOccurrenceSchedule(session, initial, days[0].Id, Moments.ScheduleIn(36), now)
            .ShouldContainError(situation == "Enrollment"
                ? TrainingSessionErrorCodes.ScheduleFrozen
                : TrainingSessionErrorCodes.OccurrenceBegun);

        session.Status.Should().Be(TrainingSessionStatus.Published);
        session.Replacements.Single().Outcome.Should().Be(TrainerReplacement.Pending);
        days[1].NeedsReplacement.Should().BeTrue();
        session.DomainEvents.Should().BeEmpty();
    }

    /// <summary>Asks the colleague to teach one class, ends the request in the way named and answers the instant it ended.</summary>
    private DateTimeOffset AskAndEnd(TrainingSession session, TrainerCalendar initial, TrainingOccurrence day, string end)
    {
        if (end.StartsWith("Expired", StringComparison.Ordinal))
        {
            var expiry = AskForAnEarlierTime(session, day);
            if (end == "ExpiredByTheWorker")
            {
                session.ExpireReplacements(expiry).ShouldBeSuccess();
            }

            return expiry;
        }

        if (end == "ReportedThenDeclined")
        {
            session.RequestReplacement([day.Id], Moments.Now).ShouldBeSuccess();
        }

        TrainingSessionPlanningDomainService.ProposeReplacement(session, _candidate, _requester, [day.Id], Moments.Now).ShouldBeSuccess();
        if (end == "Suspended")
        {
            TrainingSessionPlanningDomainService.WithdrawSubstitute(session, _candidate, Moments.Now).ShouldBeSuccess();
        }
        else
        {
            Answer(session, initial, accept: end == "Unavailable", eligible: end != "Unavailable");
        }

        return Moments.Now;
    }

    /// <summary>Brings one class to a state that still holds the session, and answers the instant it is judged at.</summary>
    private DateTimeOffset Arrange(TrainingSession session, TrainerCalendar initial, TrainingOccurrence day, string situation)
    {
        switch (situation)
        {
            case "Pending":
                return AskForAnEarlierTime(session, day).AddTicks(-1);
            case "Accepted" or "SubstituteWithdrawn":
                TrainingSessionPlanningDomainService.ProposeReplacement(session, _candidate, _requester, [day.Id], Moments.Now)
                    .ShouldBeSuccess();
                Answer(session, initial, accept: true, eligible: true);
                if (situation == "SubstituteWithdrawn")
                {
                    TrainingSessionPlanningDomainService.WithdrawSubstitute(session, _candidate, Moments.Now).ShouldBeSuccess();
                }

                return Moments.Now;
            case "Postponed":
                TrainingSessionPlanningDomainService.PostponeWithoutDate(session, initial, day.Id, Moments.Now).ShouldBeSuccess();
                return Moments.Now;
            case "MissedStart":
                AskAndEnd(session, initial, day, "Declined");
                return day.Schedule.StartsAt;
            default:
                session.RequestReplacement([day.Id], Moments.Now).ShouldBeSuccess();
                return Moments.Now;
        }
    }

    // Enrollment stays open past the time proposed, as it does when the trainer extends it meanwhile.
    private DateTimeOffset AskForAnEarlierTime(TrainingSession session, TrainingOccurrence day)
    {
        var proposed = Moments.ScheduleIn(25);
        TrainingSessionPlanningDomainService.ProposeReplacement(session, _candidate, _requester, [day.Id], Moments.Now, proposed)
            .ShouldBeSuccess();
        session.ChangeEnrollmentPeriod(EnrollmentPeriod.Create(Moments.Now.AddDays(-7), Moments.Now.AddDays(29)).ShouldBeSuccess(),
            Moments.Now).ShouldBeSuccess();
        return proposed.StartsAt;
    }

    private void Answer(TrainingSession session, TrainerCalendar initial, bool accept, bool eligible)
        => TrainingSessionPlanningDomainService.AnswerReplacement(session, _candidate, session.Replacements.Single().Id, accept, eligible,
            new Dictionary<TrainerId, TrainerCalendar> { [initial.Id] = initial }, Moments.Now, _account).ShouldBeSuccess();
}
