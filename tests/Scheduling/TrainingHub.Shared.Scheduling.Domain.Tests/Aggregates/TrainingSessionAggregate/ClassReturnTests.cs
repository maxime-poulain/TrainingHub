using AwesomeAssertions;
using TrainingHub.Shared.Common.Errors;
using TrainingHub.Shared.Common.Results;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.AttendanceSheetAggregate;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.TrainerCalendarAggregate;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.TrainingSessionAggregate;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.TrainingSessionAggregate.DomainEvents;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.TrainingSessionAggregate.ValueObjects;
using TrainingHub.Shared.Scheduling.Domain.Tests.Helpers;
using Xunit;

namespace TrainingHub.Shared.Scheduling.Domain.Tests.Aggregates.TrainingSessionAggregate;

/// <summary>A trainer takes an absence back, and a class a colleague agreed to teach returns with their consent (ADR 0212).</summary>
public sealed class ClassReturnTests
{
    private readonly TrainerCalendar _colleague = TrainerCalendar.OpenFor(TrainerId.Generate());
    private readonly UserId _requester = UserId.Generate();

    /// <summary>SES-36. A class whose absence was taken back is taught at its start, and the schedule can change again.</summary>
    [Fact]
    public void TakeBackAbsence_NobodyAsked_LetsTheTrainerTeachAsPlanned()
    {
        var (session, trainer) = Sessions.Published();
        var day = session.Occurrences.Single();
        var start = day.Schedule.StartsAt;
        session.RequestReplacement([day.Id], Moments.Now).ShouldBeSuccess();

        TrainingSessionPlanningDomainService.TakeBackAbsence(session, trainer, day.Id, start.AddTicks(-1)).ShouldBeSuccess();

        day.NeedsReplacement.Should().BeFalse();
        trainer.Commitments.Single().TrainingOccurrenceId.Should().Be(day.Id);
        Facts(session).Should().ContainSingle().Which.Should().BeEquivalentTo(new
        {
            Outcome = new { Name = "TakenBack" },
            OwnerId = trainer.Id,
            TrainingOccurrenceId = day.Id,
            CandidateId = (TrainerId?)null
        });
        TrainingSessionPlanningDomainService.TakeBackAbsence(session, trainer, day.Id, start.AddTicks(-1))
            .ShouldContainError(ErrorCodes.ConcurrencyConflict);
        TrainingSessionPlanningDomainService.ChangeDelivery(session, trainer, Deliveries.Remote(), Moments.Now).ShouldBeSuccess();
        session.ExpireReplacements(start).ShouldBeSuccess();
        day.PostponedAt.Should().BeNull();
        AttendanceSheet.Open(session, day.Id, [], start).ShouldBeSuccess().TrainerId.Should().Be(trainer.Id);
    }

    /// <summary>SES-36. The class's first start is too late, whether or not the worker has postponed it, and nothing changes.</summary>
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void TakeBackAbsence_FromTheStartOn_IsRefused(bool settled)
    {
        var (session, trainer) = Sessions.Published();
        var day = session.Occurrences.Single();
        var start = day.Schedule.StartsAt;
        session.RequestReplacement([day.Id], Moments.Now).ShouldBeSuccess();
        if (settled)
        {
            session.ExpireReplacements(start).ShouldBeSuccess();
        }

        session.ClearDomainEvents();

        TrainingSessionPlanningDomainService.TakeBackAbsence(session, trainer, day.Id, start)
            .ShouldContainError(TrainingSessionErrorCodes.TrainerSettled);

        day.NeedsReplacement.Should().BeTrue();
        session.DomainEvents.Should().BeEmpty();
    }

    /// <summary>
    /// SES-36. A colleague asked about two classes can no longer accept either once one is taken back. The
    /// other class still needs a trainer.
    /// </summary>
    [Fact]
    public void TakeBackAbsence_WhileAColleagueConsiders_EndsTheirRequestAndLeavesTheOtherClassAbsent()
    {
        var (session, trainer) = Sessions.PublishedOverTwoDays();
        var days = session.Occurrences.OrderBy(item => item.Schedule.StartsAt).ToArray();
        TrainingSessionPlanningDomainService.ProposeReplacement(
            session, _colleague, _requester, [days[0].Id, days[1].Id], Moments.Now).ShouldBeSuccess();
        var request = session.Replacements.Single();
        session.ClearDomainEvents();

        TrainingSessionPlanningDomainService.TakeBackAbsence(session, trainer, days[0].Id, Moments.Now).ShouldBeSuccess();

        request.Outcome.Should().Be("Withdrawn");
        request.AnsweredAt.Should().Be(Moments.Now);
        days.Select(day => day.NeedsReplacement).Should().Equal(false, true);
        Facts(session).Select(fact => (fact.Outcome.Name, fact.CandidateId)).Should()
            .Equal(("Withdrawn", _colleague.Id), ("TakenBack", null));
        Answer(session, trainer, _colleague, request.Id, accept: true).ShouldContainError(ErrorCodes.ConcurrencyConflict);
        _colleague.Commitments.Should().BeEmpty();
        session.ExpireReplacements(days[1].Schedule.StartsAt).ShouldBeSuccess();
        days.Select(day => day.AwaitsNewDate).Should().Equal(false, true);
    }

    /// <summary>
    /// SES-36. A request over two classes ends when the first one starts. Before the worker runs, taking the
    /// second one back records that the colleague did not answer in time, not that they were spared an answer.
    /// </summary>
    [Fact]
    public void TakeBackAbsence_AfterTheColleaguesDeadline_RecordsTheirSilence()
    {
        var (session, trainer) = Sessions.PublishedOverTwoDays();
        var days = session.Occurrences.OrderBy(item => item.Schedule.StartsAt).ToArray();
        TrainingSessionPlanningDomainService.ProposeReplacement(
            session, _colleague, _requester, [days[0].Id, days[1].Id], Moments.Now).ShouldBeSuccess();
        session.ClearDomainEvents();

        TrainingSessionPlanningDomainService.TakeBackAbsence(session, trainer, days[1].Id, days[0].Schedule.StartsAt).ShouldBeSuccess();

        session.Replacements.Single().Outcome.Should().Be("Expired");
        Facts(session).Select(fact => fact.Outcome.Name).Should().Equal("Expired", "TakenBack");
    }

    /// <summary>SES-36. A request that ended without a colleague leaves the class to take back.</summary>
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void TakeBackAbsence_AfterAnEndedRequest_Succeeds(bool declined)
    {
        var (session, trainer) = Sessions.Published();
        var day = session.Occurrences.Single();
        TrainingSessionPlanningDomainService.ProposeReplacement(session, _colleague, _requester, [day.Id], Moments.Now).ShouldBeSuccess();
        Answer(session, trainer, _colleague, session.Replacements.Single().Id, accept: !declined, eligible: declined).ShouldBeSuccess();

        TrainingSessionPlanningDomainService.TakeBackAbsence(session, trainer, day.Id, Moments.Now).ShouldBeSuccess();

        session.Replacements.Single().Outcome.Should().Be(declined ? "Declined" : "Unavailable");
        day.NeedsReplacement.Should().BeFalse();
    }

    /// <summary>
    /// SES-36. There is nothing to take back from a class nobody missed, one without a date or one a colleague
    /// teaches. The colleague keeps the class and their time.
    /// </summary>
    [Theory]
    [InlineData("Taught")]
    [InlineData("Postponed")]
    [InlineData("Colleague")]
    public void TakeBackAbsence_WithNothingToTakeBack_IsRefused(string situation)
    {
        var (session, trainer) = Sessions.PublishedOverTwoDays();
        var day = session.Occurrences.MinBy(item => item.Schedule.StartsAt)!;
        if (situation == "Postponed")
        {
            TrainingSessionPlanningDomainService.PostponeWithoutDate(session, trainer, day.Id, Moments.Now).ShouldBeSuccess();
        }
        else if (situation != "Taught")
        {
            HandOver(session, trainer, day);
        }

        var before = (day.ReplacementTrainerId, day.NeedsReplacement, _colleague.Commitments.Count, trainer.Commitments.Count);
        session.ClearDomainEvents();

        TrainingSessionPlanningDomainService.TakeBackAbsence(session, trainer, day.Id, Moments.Now)
            .ShouldContainError(ErrorCodes.ConcurrencyConflict);

        (day.ReplacementTrainerId, day.NeedsReplacement, _colleague.Commitments.Count, trainer.Commitments.Count).Should().Be(before);
        session.DomainEvents.Should().BeEmpty();
    }

    /// <summary>
    /// SES-36. Once a suspended colleague left the class with nobody, the trainer takes it back if their own
    /// calendar allows. Their time is reserved again.
    /// </summary>
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void TakeBackAbsence_AfterTheColleagueWasWithdrawn_NeedsAFreeCalendar(bool busy)
    {
        var (session, trainer) = Sessions.Published();
        var day = session.Occurrences.Single();
        HandOver(session, trainer, day);
        TrainingSessionPlanningDomainService.WithdrawSubstitute(session, _colleague, Moments.Now).ShouldBeSuccess();
        if (busy)
        {
            Occupy(trainer, day);
        }

        var result = TrainingSessionPlanningDomainService.TakeBackAbsence(session, trainer, day.Id, Moments.Now);

        if (busy)
        {
            result.ShouldContainError(TrainerCalendarErrorCodes.Overlap);
        }
        else
        {
            result.ShouldBeSuccess();
        }

        day.NeedsReplacement.Should().Be(busy);
        trainer.Commitments.Should().ContainSingle().Which.TrainingSessionId.Equals(session.Id).Should().Be(!busy);
    }

    /// <summary>An unknown class, or a session no longer published, has no absence to take back and nothing to ask back.</summary>
    [Fact]
    public void ClassOfADraftOrOfAnotherSession_IsRefused()
    {
        var (session, trainer) = Sessions.Published();
        var day = session.Occurrences.Single();
        var other = TrainingOccurrenceId.Generate();

        TrainingSessionPlanningDomainService.TakeBackAbsence(session, trainer, other, Moments.Now)
            .ShouldContainError(TrainingSessionErrorCodes.UnknownOccurrence);
        session.Unpublish(Moments.Now).ShouldBeSuccess();
        foreach (var result in new[]
        {
            TrainingSessionPlanningDomainService.TakeBackAbsence(session, trainer, day.Id, Moments.Now),
            TrainingSessionPlanningDomainService.RequestReturn(session, trainer, _requester, day.Id, Moments.Now),
            TrainingSessionPlanningDomainService.PostponeWithoutDate(session, trainer, day.Id, Moments.Now),
            session.RequestReplacement([day.Id], Moments.Now)
        })
        {
            result.ShouldBeRefusedWith(TrainingSessionErrorCodes.InvalidReplacement,
                "This session is not published, so nobody can postpone its classes or change who teaches them.");
        }
    }

    /// <summary>SES-35. An absence reported too late, about no class or twice says so, without asking for a colleague.</summary>
    [Fact]
    public void RequestReplacement_TooLateOrTwice_SaysWhy()
    {
        var (session, _) = Sessions.Published();
        var day = session.Occurrences.Single();
        const string selection = "Select at least one class of this session. None of them may have begun.";

        session.RequestReplacement([], Moments.Now).ShouldBeRefusedWith(TrainingSessionErrorCodes.InvalidReplacement, selection);
        session.RequestReplacement([day.Id], day.Schedule.StartsAt)
            .ShouldBeRefusedWith(TrainingSessionErrorCodes.InvalidReplacement, selection);
        day.NeedsReplacement.Should().BeFalse();

        session.RequestReplacement([day.Id], Moments.Now).ShouldBeSuccess();
        session.RequestReplacement([day.Id], Moments.Now).ShouldBeRefusedWith(
            TrainingSessionErrorCodes.InvalidReplacement, "An absence is already reported for at least one of these classes.");
    }

    /// <summary>SES-37. The trainer cannot be their own replacement, which would take the class without its colleague's consent.</summary>
    [Fact]
    public void ProposeReplacement_OfTheSessionsTrainer_IsRefusedWhileAColleagueTeaches()
    {
        var (session, trainer) = Sessions.Published();
        var day = session.Occurrences.Single();
        HandOver(session, trainer, day);

        TrainingSessionPlanningDomainService.ProposeReplacement(session, trainer, _requester, [day.Id], Moments.Now)
            .ShouldContainError(TrainingSessionErrorCodes.InvalidReplacement);

        day.ReplacementTrainerId.Should().Be(_colleague.Id);
        day.NeedsReplacement.Should().BeFalse();
        session.Replacements.Should().ContainSingle();
    }

    /// <summary>A postponed class belongs to nobody. Its trainer still gives it a new date and teaches it.</summary>
    [Fact]
    public void RescheduleOccurrence_OfAPostponedClass_StillGivesItToItsTrainer()
    {
        var (session, trainer) = Sessions.Published();
        var day = session.Occurrences.Single();
        HandOver(session, trainer, day);
        TrainingSessionPlanningDomainService.PostponeWithoutDate(session, _colleague, day.Id, Moments.Now).ShouldBeSuccess();

        TrainingSessionPlanningDomainService.RescheduleOccurrence(session, trainer, day.Id, Moments.ScheduleIn(31),
            RescheduleReason.Unforeseen, _requester, Moments.Now).ShouldBeSuccess();

        day.NeedsReplacement.Should().BeFalse();
        day.ReplacementTrainerId.Should().BeNull();
        trainer.Commitments.Single().Schedule.Should().Be(Moments.ScheduleIn(31));
    }

    /// <summary>
    /// SES-37. The colleague who gives a class back frees their time and its trainer teaches it. While they
    /// consider it, they remain its trainer and the session keeps its schedule.
    /// </summary>
    [Fact]
    public void AnswerReturn_WithConsent_MovesTheClassAndTheTime()
    {
        var (session, trainer) = Sessions.Published();
        var day = session.Occurrences.Single();
        HandOver(session, trainer, day);
        session.ClearDomainEvents();

        TrainingSessionPlanningDomainService.RequestReturn(session, trainer, _requester, day.Id, Moments.Now).ShouldBeSuccess();

        var request = session.Replacements.Last();
        request.ExpiresAt.Should().Be(day.Schedule.StartsAt);
        ReplacementConsent.AnsweredBy(session, request).Should().Be(_colleague.Id);
        Facts(session).Should().ContainSingle().Which.Should().BeEquivalentTo(new
        {
            Outcome = new { Name = "ReturnRequested" },
            CandidateId = _colleague.Id,
            OwnerId = trainer.Id,
            RequestedBy = _requester
        });
        day.ReplacementTrainerId.Should().Be(_colleague.Id);
        day.NeedsReplacement.Should().BeFalse();
        trainer.Commitments.Should().BeEmpty();
        session.Unpublish(Moments.Now).ShouldContainError(TrainingSessionErrorCodes.InvalidReplacement);
        session.RequestReplacement([day.Id], Moments.Now).ShouldContainError(TrainingSessionErrorCodes.HeldByAColleague);
        TrainingSessionPlanningDomainService.RequestReturn(session, trainer, _requester, day.Id, Moments.Now)
            .ShouldContainError(ErrorCodes.ConcurrencyConflict);
        Answer(session, trainer, trainer, request.Id, accept: true).ShouldContainError(ErrorCodes.NotFound);

        AnswerReturn(session, trainer, request.Id, accept: true, day.Schedule.StartsAt.AddTicks(-1)).ShouldBeSuccess();

        request.Outcome.Should().Be("ReturnAccepted");
        day.ReplacementTrainerId.Should().BeNull();
        day.NeedsReplacement.Should().BeFalse();
        trainer.Commitments.Single().TrainingOccurrenceId.Should().Be(day.Id);
        _colleague.Commitments.Should().BeEmpty();
        Facts(session).Last().Should().BeEquivalentTo(new { Outcome = new { Name = "ReturnAccepted" }, CandidateId = _colleague.Id });
        AttendanceSheet.Open(session, day.Id, [], day.Schedule.StartsAt).ShouldBeSuccess().TrainerId.Should().Be(trainer.Id);
        AnswerReturn(session, trainer, request.Id, accept: true, Moments.Now).ShouldContainError(ErrorCodes.NotFound);
    }

    /// <summary>
    /// SES-35. A colleague's acceptance holds the session while one of its classes is with them, and no longer
    /// once they gave the last one back.
    /// </summary>
    [Fact]
    public void ReturnOfTheLastClass_ReleasesTheSchedule()
    {
        var (session, trainer) = Sessions.PublishedOverTwoDays();
        var days = session.Occurrences.OrderBy(item => item.Schedule.StartsAt).ToArray();
        HandOver(session, trainer, days);

        AskAndGiveBack(days[0]);
        session.Unpublish(Moments.Now).ShouldContainError(TrainingSessionErrorCodes.InvalidReplacement);
        AskAndGiveBack(days[1]);

        TrainingSessionPlanningDomainService.ChangeOccurrenceSchedule(session, trainer, days[1].Id, Moments.ScheduleIn(36), Moments.Now)
            .ShouldBeSuccess();
        session.Unpublish(Moments.Now).ShouldBeSuccess();

        void AskAndGiveBack(TrainingOccurrence day)
        {
            TrainingSessionPlanningDomainService.RequestReturn(session, trainer, _requester, day.Id, Moments.Now).ShouldBeSuccess();
            AnswerReturn(session, trainer, session.Replacements.Last().Id, accept: true, Moments.Now).ShouldBeSuccess();
        }
    }

    /// <summary>SES-35. An acceptance the colleague gave back no longer holds the class once a later request for it was declined.</summary>
    [Fact]
    public void AnotherAbsence_AfterAReturn_IsHeldOnlyByItsOwnRequest()
    {
        var (session, trainer) = Sessions.Published();
        var day = session.Occurrences.Single();
        HandOver(session, trainer, day);
        TrainingSessionPlanningDomainService.RequestReturn(session, trainer, _requester, day.Id, Moments.Now).ShouldBeSuccess();
        AnswerReturn(session, trainer, session.Replacements.Last().Id, accept: true, Moments.Now).ShouldBeSuccess();
        var other = TrainerCalendar.OpenFor(TrainerId.Generate());
        TrainingSessionPlanningDomainService.ProposeReplacement(session, other, _requester, [day.Id], Moments.Now).ShouldBeSuccess();
        session.Unpublish(Moments.Now).ShouldContainError(TrainingSessionErrorCodes.InvalidReplacement);

        Answer(session, trainer, other, session.Replacements.Last().Id, accept: false).ShouldBeSuccess();

        session.Unpublish(Moments.Now).ShouldBeSuccess();
        day.NeedsReplacement.Should().BeFalse();
    }

    /// <summary>
    /// SES-35. A colleague who lost the class left it in nobody's calendar. A request that ended without
    /// moving it changes nothing, so the trainer's time must be reserved before the session is a draft again.
    /// </summary>
    [Theory]
    [InlineData("TheColleagueRefusedToReturnIt")]
    [InlineData("TheTrainerDeclined")]
    [InlineData("AnotherColleagueDeclined")]
    public void AClassItsColleagueLost_HoldsTheSessionUntilTheTrainerTakesItBack(string ended)
    {
        var (session, trainer) = Sessions.Published();
        var day = session.Occurrences.Single();
        HandOver(session, trainer, day);
        if (ended != "AnotherColleagueDeclined")
        {
            TrainingSessionPlanningDomainService.RequestReturn(session, trainer, _requester, day.Id, Moments.Now).ShouldBeSuccess();
        }

        if (ended == "TheColleagueRefusedToReturnIt")
        {
            AnswerReturn(session, trainer, session.Replacements.Last().Id, accept: false, Moments.Now).ShouldBeSuccess();
        }

        TrainingSessionPlanningDomainService.WithdrawSubstitute(session, _colleague, Moments.Now).ShouldBeSuccess();
        if (ended == "TheTrainerDeclined")
        {
            Answer(session, trainer, trainer, session.Replacements.Last().Id, accept: false).ShouldBeSuccess();
        }
        else if (ended == "AnotherColleagueDeclined")
        {
            AskAnotherColleagueWhoDeclines(session, trainer, day);
        }

        session.Unpublish(Moments.Now).ShouldContainError(TrainingSessionErrorCodes.InvalidReplacement);

        day.NeedsReplacement.Should().BeTrue();
        trainer.Commitments.Should().BeEmpty();
        TrainingSessionPlanningDomainService.TakeBackAbsence(session, trainer, day.Id, Moments.Now).ShouldBeSuccess();
        session.Unpublish(Moments.Now).ShouldBeSuccess();
        trainer.Commitments.Single().TrainingOccurrenceId.Should().Be(day.Id);
    }

    /// <summary>SES-35. The acceptance of a colleague who lost the class counts again for a later absence, until that one is taken back too.</summary>
    [Fact]
    public void AnotherAbsence_AfterTheTrainerTookTheClassBack_HoldsTheSessionUntilItIsTakenBack()
    {
        var (session, trainer) = Sessions.Published();
        var day = session.Occurrences.Single();
        HandOver(session, trainer, day);
        TrainingSessionPlanningDomainService.WithdrawSubstitute(session, _colleague, Moments.Now).ShouldBeSuccess();
        TrainingSessionPlanningDomainService.TakeBackAbsence(session, trainer, day.Id, Moments.Now).ShouldBeSuccess();
        AskAnotherColleagueWhoDeclines(session, trainer, day);
        session.Unpublish(Moments.Now).ShouldContainError(TrainingSessionErrorCodes.InvalidReplacement);

        TrainingSessionPlanningDomainService.TakeBackAbsence(session, trainer, day.Id, Moments.Now).ShouldBeSuccess();

        session.Unpublish(Moments.Now).ShouldBeSuccess();
        trainer.Commitments.Should().ContainSingle();
    }

    /// <summary>SES-37. A refusal, a late answer and a trainer who is no longer free all leave the class with the colleague.</summary>
    [Theory]
    [InlineData("Declined", "ReturnDeclined")]
    [InlineData("Late", "ReturnExpired")]
    [InlineData("Unavailable", "ReturnUnavailable")]
    [InlineData("Busy", "ReturnUnavailable")]
    public void AnswerReturn_WithoutConsentOrTime_LeavesTheClassWithTheColleague(string situation, string outcome)
    {
        var (session, trainer) = Sessions.Published();
        var day = session.Occurrences.Single();
        HandOver(session, trainer, day);
        TrainingSessionPlanningDomainService.RequestReturn(session, trainer, _requester, day.Id, Moments.Now).ShouldBeSuccess();
        if (situation == "Busy")
        {
            Occupy(trainer, day);
        }

        var request = session.Replacements.Last();
        TrainingSessionPlanningDomainService.AnswerReturn(session, _colleague, trainer, request.Id, situation != "Declined",
            situation != "Unavailable", situation == "Late" ? day.Schedule.StartsAt : Moments.Now).ShouldBeSuccess();

        request.Outcome.Should().Be(outcome);
        day.ReplacementTrainerId.Should().Be(_colleague.Id);
        day.NeedsReplacement.Should().BeFalse();
        _colleague.Commitments.Single().TrainingOccurrenceId.Should().Be(day.Id);
        trainer.Commitments.Should().NotContain(item => item.TrainingOccurrenceId == day.Id);
        Facts(session).Last().Should().BeEquivalentTo(new { Outcome = new { Name = outcome }, CandidateId = _colleague.Id, RequestedBy = _requester });
        AnswerReturn(session, trainer, request.Id, accept: true, Moments.Now).ShouldContainError(ErrorCodes.ConcurrencyConflict);
    }

    /// <summary>SES-37. Silence at the start closes the request. The colleague teaches and the class is not postponed.</summary>
    [Fact]
    public void ExpireReplacements_WithAnUnansweredReturn_LetsTheColleagueTeach()
    {
        var (session, trainer) = Sessions.Published();
        var day = session.Occurrences.Single();
        var start = day.Schedule.StartsAt;
        HandOver(session, trainer, day);
        TrainingSessionPlanningDomainService.RequestReturn(session, trainer, _requester, day.Id, Moments.Now).ShouldBeSuccess();
        session.ExpireReplacements(start.AddTicks(-1)).ShouldBeSuccess();
        session.Replacements.Last().Outcome.Should().Be(TrainerReplacement.ReturnRequested);
        session.ClearDomainEvents();

        session.ExpireReplacements(start).ShouldBeSuccess();
        session.ExpireReplacements(start).ShouldBeSuccess();

        Facts(session).Should().ContainSingle().Which.Outcome.Name.Should().Be("ReturnExpired");
        day.PostponedAt.Should().BeNull();
        AttendanceSheet.Open(session, day.Id, [], start).ShouldBeSuccess().TrainerId.Should().Be(_colleague.Id);
    }

    /// <summary>SES-37. Nothing is asked of a class that began, one its trainer teaches, or a time that no longer suits them.</summary>
    [Theory]
    [InlineData("Begun", "TrainingSession.TrainerSettled")]
    [InlineData("OwnClass", "ConcurrencyConflict")]
    [InlineData("Busy", "TrainerCalendar.Overlap")]
    public void RequestReturn_WithNothingToAsk_IsRefused(string situation, string code)
    {
        var (session, trainer) = Sessions.Published();
        var day = session.Occurrences.Single();
        if (situation != "OwnClass")
        {
            HandOver(session, trainer, day);
        }

        if (situation == "Busy")
        {
            Occupy(trainer, day);
        }

        var requests = session.Replacements.Count;
        session.ClearDomainEvents();

        var result = TrainingSessionPlanningDomainService.RequestReturn(session, trainer, _requester, day.Id,
            situation == "Begun" ? day.Schedule.StartsAt : Moments.Now);

        result.ShouldBeFailure().Should().ContainSingle().Which.ErrorCode.Value.Should().Be(code);
        session.Replacements.Should().HaveCount(requests);
        session.DomainEvents.Should().BeEmpty();
    }

    /// <summary>
    /// NOT-55. Whoever cancels the class, or the whole session, ends the question without a fact of its own: the
    /// cancellation tells the colleague, once.
    /// </summary>
    /// <param name="wholeSession">Whether the whole session is canceled, rather than the class alone.</param>
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void UnansweredReturn_OfACanceledClass_EndsWithoutAFactOfItsOwn(bool wholeSession)
    {
        var (session, trainer, day) = AskedBack();

        (wholeSession
            ? TrainingSessionPlanningDomainService.Cancel(session, trainer, Cancellations.ByTheTrainer(Moments.Now))
            : TrainingSessionPlanningDomainService.CancelOccurrence(
                session, _colleague, day.Id, Cancellations.ByTheTrainer(Moments.Now), [])).ShouldBeSuccess();

        session.Replacements.Last().Should().BeEquivalentTo(new { Outcome = "ReturnWithdrawn", AnsweredAt = Moments.Now });
        Facts(session).Should().BeEmpty();
        if (wholeSession)
        {
            FreedColleagues.WereAskedBack(session, day.Id).Should().BeTrue();
        }
        else
        {
            var canceled = session.DomainEvents.OfType<TrainingOccurrenceCanceledDomainEvent>().Single();
            canceled.EndedReturnId.Should().Be(session.Replacements.Last().Id);
            canceled.AssignedTrainerId.Should().Be(_colleague.Id);
        }
    }

    /// <summary>
    /// The question still ends with its own notice when no cancellation tells the colleague: its trainer is withdrawn
    /// from a class that goes on, or the class had begun before anybody recorded that the question expired.
    /// </summary>
    /// <param name="begun">Whether the session is canceled once the class has begun.</param>
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void UnansweredReturn_ThatNoCancellationTells_IsWithdrawnWithItsOwnNotice(bool begun)
    {
        var (session, trainer, day) = AskedBack();

        (begun
            ? TrainingSessionPlanningDomainService.Cancel(session, trainer, Cancellations.ByTheTrainer(day.Schedule.StartsAt))
            : TrainingSessionPlanningDomainService.WithdrawSubstitute(session, trainer, Moments.Now)).ShouldBeSuccess();

        var fact = Facts(session).Should().ContainSingle().Which;
        fact.Outcome.Name.Should().Be("ReturnWithdrawn");
        fact.CandidateId.Should().Be(_colleague.Id);
    }

    /// <summary>When the colleague is suspended before answering, nobody is left to consent and the trainer only has to confirm.</summary>
    [Fact]
    public void WithdrawSubstitute_WithAnUnansweredReturn_LeavesTheAnswerToTheTrainer()
    {
        var (session, trainer) = Sessions.Published();
        var day = session.Occurrences.Single();
        HandOver(session, trainer, day);
        TrainingSessionPlanningDomainService.RequestReturn(session, trainer, _requester, day.Id, Moments.Now).ShouldBeSuccess();
        session.ClearDomainEvents();

        TrainingSessionPlanningDomainService.WithdrawSubstitute(session, _colleague, Moments.Now).ShouldBeSuccess();

        var request = session.Replacements.Last();
        ReplacementConsent.AnsweredBy(session, request).Should().Be(trainer.Id);
        Facts(session).Select(fact => (fact.Outcome.Name, fact.CandidateId)).Should()
            .Equal(("Unavailable", _colleague.Id), ("Pending", trainer.Id));
        TrainingSessionPlanningDomainService.TakeBackAbsence(session, trainer, day.Id, Moments.Now).ShouldBeSuccess();
        trainer.Commitments.Single().TrainingOccurrenceId.Should().Be(day.Id);
    }

    private (TrainingSession Session, TrainerCalendar Trainer, TrainingOccurrence Day) AskedBack()
    {
        var (session, trainer) = Sessions.PublishedOverTwoDays();
        var day = session.Occurrences.MinBy(item => item.Schedule.StartsAt)!;
        HandOver(session, trainer, day);
        TrainingSessionPlanningDomainService.RequestReturn(session, trainer, _requester, day.Id, Moments.Now).ShouldBeSuccess();
        session.ClearDomainEvents();
        return (session, trainer, day);
    }

    private static IEnumerable<TrainerReplacementChangedDomainEvent> Facts(TrainingSession session)
        => session.DomainEvents.OfType<TrainerReplacementChangedDomainEvent>();

    private static void Occupy(TrainerCalendar calendar, TrainingOccurrence day)
        => TrainingSessionPlanningDomainService.PlanOccurrence(Sessions.DraftFor(calendar).Session, calendar,
            TrainingOccurrenceId.Generate(), day.Schedule, Moments.Now).ShouldBeSuccess();

    private void HandOver(TrainingSession session, TrainerCalendar trainer, params TrainingOccurrence[] days)
    {
        TrainingSessionPlanningDomainService.ProposeReplacement(
            session, _colleague, _requester, [.. days.Select(day => day.Id)], Moments.Now).ShouldBeSuccess();
        Answer(session, trainer, _colleague, session.Replacements.Last().Id, accept: true).ShouldBeSuccess();
    }

    private void AskAnotherColleagueWhoDeclines(TrainingSession session, TrainerCalendar trainer, TrainingOccurrence day)
    {
        var other = TrainerCalendar.OpenFor(TrainerId.Generate());
        TrainingSessionPlanningDomainService.ProposeReplacement(session, other, _requester, [day.Id], Moments.Now).ShouldBeSuccess();
        Answer(session, trainer, other, session.Replacements.Last().Id, accept: false).ShouldBeSuccess();
    }

    private Result Answer(TrainingSession session, TrainerCalendar trainer, TrainerCalendar answering,
        TrainerReplacementId request, bool accept, bool eligible = true)
        => TrainingSessionPlanningDomainService.AnswerReplacement(session, answering, request, accept, eligible,
            new Dictionary<TrainerId, TrainerCalendar> { [trainer.Id] = trainer, [_colleague.Id] = _colleague }, Moments.Now, UserId.Generate());

    private Result AnswerReturn(
        TrainingSession session, TrainerCalendar trainer, TrainerReplacementId request, bool accept, DateTimeOffset now)
        => TrainingSessionPlanningDomainService.AnswerReturn(session, _colleague, trainer, request, accept, true, now);
}
