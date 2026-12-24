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

/// <summary>A colleague who agreed to teach a class keeps it until they give it up themselves (ADR 0214).</summary>
public sealed class HeldClassTests
{
    private readonly TrainerCalendar _colleague = TrainerCalendar.OpenFor(TrainerId.Generate());
    private readonly TrainerCalendar _other = TrainerCalendar.OpenFor(TrainerId.Generate());
    private readonly UserId _requester = UserId.Generate();

    /// <summary>
    /// SES-38. Asking another colleague or reporting the absence again is refused, whatever that colleague
    /// would have answered. The one who agreed teaches the class at its start.
    /// </summary>
    [Theory]
    [InlineData("AnotherColleagueStaysSilent")]
    [InlineData("AnotherColleagueAccepts")]
    [InlineData("AbsenceReportedAgain")]
    public void AHeldClass_WhateverIsAskedNext_IsTaughtByTheColleagueWhoAgreed(string road)
    {
        var (session, trainer) = Sessions.Published();
        var day = session.Occurrences.Single();
        var start = day.Schedule.StartsAt;
        HandOver(session, trainer, day);

        var result = road == "AbsenceReportedAgain"
            ? session.RequestReplacement([day.Id], Moments.Now)
            : TrainingSessionPlanningDomainService.ProposeReplacement(session, _other, _requester, [day.Id], Moments.Now);
        if (road == "AnotherColleagueAccepts")
        {
            result = result.Bind(() => Answer(session, trainer, _other, accept: true));
        }

        session.ExpireReplacements(start).ShouldBeSuccess();
        new { day.ReplacementTrainerId, day.AwaitsNewDate }.Should().BeEquivalentTo(
            new { ReplacementTrainerId = _colleague.Id, AwaitsNewDate = false }, "the colleague agreed and never gave the class up");
        result.ShouldBeFailure().Should().ContainSingle().Which.ErrorCode.Value.Should().Be("TrainingSession.HeldByAColleague");
        AttendanceSheet.Open(session, day.Id, [], start).ShouldBeSuccess().TrainerId.Should().Be(_colleague.Id);
    }

    /// <summary>
    /// SES-38. A selection is asked of one colleague as a whole, so one held class refuses all of it. Nobody is
    /// invited, nothing is announced and the free class awaits nobody.
    /// </summary>
    /// <param name="named">Whether another colleague is asked, rather than the absence only reported.</param>
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void ASelection_WithOneHeldClass_IsRefusedWhole(bool named)
    {
        var (session, trainer) = Sessions.PublishedOverTwoDays();
        var days = Days(session);
        HandOver(session, trainer, days[1]);
        session.ClearDomainEvents();

        var result = named
            ? TrainingSessionPlanningDomainService.ProposeReplacement(session, _other, _requester, [days[0].Id, days[1].Id], Moments.Now)
            : session.RequestReplacement([days[0].Id, days[1].Id], Moments.Now);

        result.ShouldBeFailure().Should().ContainSingle().Which.ErrorCode.Should().Be(TrainingSessionErrorCodes.HeldByAColleague);
        days.Select(day => day.NeedsReplacement).Should().Equal(false, false);
        days.Select(day => day.ReplacementTrainerId).Should().Equal(null, _colleague.Id);
        session.Replacements.Should().ContainSingle();
        session.DomainEvents.Should().BeEmpty();
        TrainingSessionPlanningDomainService.ProposeReplacement(session, _other, _requester, [days[0].Id], Moments.Now).ShouldBeSuccess();
    }

    /// <summary>
    /// SES-38. While its trainer asks for the class back, the refusal still says that a colleague holds it,
    /// whether another colleague is asked or the one who teaches it.
    /// </summary>
    [Fact]
    public void ProposeReplacement_WhileTheClassIsAskedBack_SaysAColleagueHoldsIt()
    {
        var (session, trainer) = Sessions.Published();
        var day = session.Occurrences.Single();
        HandOver(session, trainer, day);
        TrainingSessionPlanningDomainService.RequestReturn(session, trainer, _requester, day.Id, Moments.Now).ShouldBeSuccess();

        foreach (var calendar in new[] { _other, _colleague })
        {
            TrainingSessionPlanningDomainService.ProposeReplacement(session, calendar, _requester, [day.Id], Moments.Now)
                .ShouldContainError(TrainingSessionErrorCodes.HeldByAColleague);
        }

        session.Replacements.Last().Outcome.Should().Be(TrainerReplacement.ReturnRequested);
    }

    /// <summary>
    /// SES-38. Until the last instant before the start, the colleague gives the class up. Their time is free at
    /// once, the trainer is told, and the class awaits cover from anybody, that colleague included.
    /// </summary>
    /// <param name="sameColleague">Whether the trainer then asks the colleague who gave it up, rather than another one.</param>
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void GiveUpClass_BeforeTheStart_FreesTheColleagueAndReopensTheSearch(bool sameColleague)
    {
        var (session, trainer) = Sessions.Published();
        var day = session.Occurrences.Single();
        HandOver(session, trainer, day);
        session.ClearDomainEvents();
        var now = day.Schedule.StartsAt.AddTicks(-1);

        TrainingSessionPlanningDomainService.GiveUpClass(session, _colleague, day.Id, now).ShouldBeSuccess();

        day.Should().BeEquivalentTo(new { ReplacementTrainerId = (TrainerId?)null, NeedsReplacement = true, AwaitsNewDate = false });
        _colleague.Commitments.Should().BeEmpty();
        trainer.Commitments.Should().BeEmpty();
        Facts(session).Should().ContainSingle().Which.Should().BeEquivalentTo(new
        {
            Outcome = new { Name = "GivenUp" },
            ProposalId = (TrainerReplacementId?)null,
            CandidateId = _colleague.Id,
            OwnerId = trainer.Id,
            RequestedBy = (UserId?)null,
            FirstSlot = day.Schedule,
            TrainingOccurrenceId = day.Id
        });
        var next = sameColleague ? _colleague : _other;
        TrainingSessionPlanningDomainService.ProposeReplacement(session, next, _requester, [day.Id], Moments.Now).ShouldBeSuccess();
        Answer(session, trainer, next, accept: true).ShouldBeSuccess();
        day.ReplacementTrainerId.Should().Be(next.Id);
    }

    /// <summary>SES-38. The hours of a class given up are free, so the colleague plans another class in them.</summary>
    [Fact]
    public void GiveUpClass_LeavesItsHoursToAnotherClassOfTheColleague()
    {
        var (session, trainer) = Sessions.Published();
        var day = session.Occurrences.Single();
        HandOver(session, trainer, day);

        TrainingSessionPlanningDomainService.GiveUpClass(session, _colleague, day.Id, Moments.Now).ShouldBeSuccess();

        Occupy(_colleague, day);
        _colleague.Commitments.Should().ContainSingle().Which.TrainingSessionId.Should().NotBe(session.Id);
    }

    /// <summary>
    /// SES-38. Nothing changes for a class that began, one somebody else teaches, or one already given up.
    /// </summary>
    [Theory]
    [InlineData("Begun", "TrainingSession.TrainerSettled")]
    [InlineData("AnotherTrainer", "NotFound")]
    [InlineData("TheSessionsTrainer", "NotFound")]
    [InlineData("Twice", "NotFound")]
    [InlineData("Postponed", "NotFound")]
    [InlineData("UnknownClass", "TrainingSession.UnknownOccurrence")]
    [InlineData("Canceled", "TrainingSession.InvalidReplacement")]
    public void GiveUpClass_ByNobodyWhoHoldsItInTime_IsRefused(string situation, string code)
    {
        var (session, trainer) = Sessions.Published();
        var day = session.Occurrences.Single();
        HandOver(session, trainer, day);
        if (situation == "Twice")
        {
            TrainingSessionPlanningDomainService.GiveUpClass(session, _colleague, day.Id, Moments.Now).ShouldBeSuccess();
        }
        else if (situation == "Postponed")
        {
            TrainingSessionPlanningDomainService.PostponeWithoutDate(session, _colleague, day.Id, Moments.Now).ShouldBeSuccess();
        }
        else if (situation == "Canceled")
        {
            TrainingSessionPlanningDomainService.Cancel(session, trainer, Cancellations.ByTheTrainer(Moments.Now)).ShouldBeSuccess();
        }

        var caller = situation switch { "AnotherTrainer" => _other, "TheSessionsTrainer" => trainer, _ => _colleague };
        var before = (day.ReplacementTrainerId, day.NeedsReplacement, day.PostponedAt, _colleague.Commitments.Count);
        session.ClearDomainEvents();

        TrainingSessionPlanningDomainService.GiveUpClass(session, caller,
                situation == "UnknownClass" ? TrainingOccurrenceId.Generate() : day.Id,
                situation == "Begun" ? day.Schedule.StartsAt : Moments.Now)
            .ShouldBeFailure().Should().ContainSingle().Which.ErrorCode.Value.Should().Be(code);

        (day.ReplacementTrainerId, day.NeedsReplacement, day.PostponedAt, _colleague.Commitments.Count).Should().Be(before);
        session.DomainEvents.Should().BeEmpty();
    }

    /// <summary>
    /// SES-38. Asked to give the class back, the colleague gives it up instead. The question ends with it, and
    /// the trainer is told once.
    /// </summary>
    [Fact]
    public void GiveUpClass_WhileItIsAskedBack_TellsTheTrainerOnce()
    {
        var (session, trainer) = Sessions.Published();
        var day = session.Occurrences.Single();
        HandOver(session, trainer, day);
        TrainingSessionPlanningDomainService.RequestReturn(session, trainer, _requester, day.Id, Moments.Now).ShouldBeSuccess();
        session.ClearDomainEvents();

        TrainingSessionPlanningDomainService.GiveUpClass(session, _colleague, day.Id, Moments.Now).ShouldBeSuccess();

        Facts(session).Should().ContainSingle().Which.Outcome.Name.Should().Be("GivenUp");
        var request = session.Replacements.Last();
        request.Should().BeEquivalentTo(new { Outcome = "ReturnWithdrawn", AnsweredAt = Moments.Now });
        TrainingSessionPlanningDomainService.AnswerReturn(session, _colleague, trainer, request.Id, true, true, Moments.Now)
            .ShouldContainError(ErrorCodes.NotFound);
        session.ExpireReplacements(day.Schedule.StartsAt).ShouldBeSuccess();
        Facts(session).Select(fact => fact.Outcome.Name).Should().Equal("GivenUp", "Postponed");
    }

    /// <summary>
    /// NOT-54. The fact names the colleague who held the class when it was postponed: once it has a new date it is
    /// its trainer's again, and nobody could tell who had to be told. A request to give it back ends in that fact.
    /// </summary>
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void PostponeWithoutDate_OfAHeldClass_NamesItsColleagueOnce(bool askedBack)
    {
        var (session, trainer) = Sessions.Published();
        var day = session.Occurrences.Single();
        HandOver(session, trainer, day);
        if (askedBack)
        {
            TrainingSessionPlanningDomainService.RequestReturn(session, trainer, _requester, day.Id, Moments.Now).ShouldBeSuccess();
        }

        session.ClearDomainEvents();

        TrainingSessionPlanningDomainService.PostponeWithoutDate(session, _colleague, day.Id, Moments.Now).ShouldBeSuccess();

        var fact = Facts(session).Should().ContainSingle().Which;
        fact.Outcome.Name.Should().Be("Postponed");
        fact.CandidateId.Should().Be(_colleague.Id);
        (fact.ProposalId == session.Replacements.Last().Id).Should().Be(askedBack);
        session.Replacements.Last().Outcome.Should().Be(askedBack ? "ReturnWithdrawn" : "Accepted");
        _colleague.Commitments.Should().BeEmpty();
    }

    /// <summary>NOT-54. Nobody is named for a class its trainer was to teach, a class given up or an uncovered start.</summary>
    [Theory]
    [InlineData("NeverCovered")]
    [InlineData("GivenUp")]
    [InlineData("UncoveredStart")]
    public void Postponement_OfAClassNobodyHolds_NamesNoColleague(string situation)
    {
        var (session, trainer) = Sessions.Published();
        var day = session.Occurrences.Single();
        if (situation != "NeverCovered")
        {
            HandOver(session, trainer, day);
            TrainingSessionPlanningDomainService.GiveUpClass(session, _colleague, day.Id, Moments.Now).ShouldBeSuccess();
        }

        session.ClearDomainEvents();

        (situation == "UncoveredStart"
            ? session.ExpireReplacements(day.Schedule.StartsAt)
            : TrainingSessionPlanningDomainService.PostponeWithoutDate(session, trainer, day.Id, Moments.Now)).ShouldBeSuccess();

        var fact = Facts(session).Should().ContainSingle().Which;
        fact.Outcome.Name.Should().Be("Postponed");
        fact.CandidateId.Should().BeNull();
        fact.ProposalId.Should().BeNull();
    }

    /// <summary>
    /// NOT-55. Whoever ends the session, the trainer or the system for any of its causes, the colleague who was still
    /// to teach its class is named, and their unanswered question ends with it.
    /// </summary>
    [Theory]
    [InlineData("Trainer")]
    [InlineData("BelowMinimum")]
    [InlineData("TrainingUnpublished")]
    [InlineData("TrainingDeleted")]
    [InlineData("TrainerSuspended")]
    [InlineData("TrainerDeleted")]
    public void ACanceledSession_ByAnyRoad_NamesTheColleagueStillToTeach(string road)
    {
        var (session, trainer) = Sessions.Published();
        var day = session.Occurrences.Single();
        HandOver(session, trainer, day);
        TrainingSessionPlanningDomainService.RequestReturn(session, trainer, _requester, day.Id, Moments.Now).ShouldBeSuccess();
        FreedColleagues.ClassesTheyWereToTeach(session).Should().BeEmpty("the session still takes place");
        session.ClearDomainEvents();

        (road switch
        {
            "Trainer" => TrainingSessionPlanningDomainService.Cancel(session, trainer, Cancellations.ByTheTrainer(Moments.Now)),
            "BelowMinimum" => TrainingSessionPlanningDomainService.SettleEnrollment(session, trainer, session.EnrollmentPeriod!.ClosesAt),
            "TrainingUnpublished" => TrainingSessionPlanningDomainService.WithdrawTraining(
                session, trainer, TrainingWithdrawal.Reversible, Moments.Now),
            "TrainingDeleted" => TrainingSessionPlanningDomainService.WithdrawTraining(
                session, trainer, TrainingWithdrawal.Final, Moments.Now),
            "TrainerSuspended" => TrainingSessionPlanningDomainService.WithdrawTrainer(
                session, trainer, TrainerWithdrawal.Reversible, Moments.Now),
            _ => TrainingSessionPlanningDomainService.WithdrawTrainer(session, trainer, TrainerWithdrawal.Final, Moments.Now)
        }).ShouldBeSuccess();

        session.DomainEvents.Should().ContainSingle().Which.Should().BeOfType<TrainingSessionCanceledDomainEvent>();
        FreedColleagues.ClassesTheyWereToTeach(session).Should().Equal(day);
        day.ReplacementTrainerId.Should().Be(_colleague.Id);
        FreedColleagues.WereAskedBack(session, day.Id).Should().BeTrue();
    }

    /// <summary>
    /// NOT-55. Only the classes colleagues still hold and that have not begun are named, soonest first. One given up,
    /// one postponed, one nobody accepted and one its trainer teaches are not.
    /// </summary>
    /// <param name="ticksAfterTheFirstStart">When the session is canceled, from the start of its first class.</param>
    /// <param name="expected">The classes named, by their place in the session.</param>
    [Theory]
    [InlineData(-1, new[] { 0, 1, 2, 3 })]
    [InlineData(0, new[] { 1, 2, 3 })]
    public void ACanceledSession_NamesOnlyTheClassesColleaguesWereStillToTeach(int ticksAfterTheFirstStart, int[] expected)
    {
        var (session, trainer) = Sessions.PublishedWeekly(weeks: 8);
        var days = Days(session);
        HandOver(session, trainer, days[1], days[0], days[3], days[4], days[5]);
        TrainingSessionPlanningDomainService.ProposeReplacement(session, _other, _requester, [days[2].Id], Moments.Now).ShouldBeSuccess();
        Answer(session, trainer, _other, accept: true).ShouldBeSuccess();
        TrainingSessionPlanningDomainService.GiveUpClass(session, _colleague, days[4].Id, Moments.Now).ShouldBeSuccess();
        TrainingSessionPlanningDomainService.PostponeWithoutDate(session, _colleague, days[5].Id, Moments.Now).ShouldBeSuccess();
        TrainingSessionPlanningDomainService.ProposeReplacement(session, _other, _requester, [days[6].Id], Moments.Now).ShouldBeSuccess();
        session.ClearDomainEvents();

        TrainingSessionPlanningDomainService.Cancel(session, trainer,
            Cancellations.ByTheTrainer(days[0].Schedule.StartsAt.AddTicks(ticksAfterTheFirstStart))).ShouldBeSuccess();

        FreedColleagues.ClassesTheyWereToTeach(session).Should().Equal(expected.Select(index => days[index]));
        FreedColleagues.ClassesTheyWereToTeach(session).Select(day => day.ReplacementTrainerId).Distinct().Should().Equal(_colleague.Id, _other.Id);
        Facts(session).Should().ContainSingle().Which.Outcome.Name.Should().Be("Expired", "the invitation nobody answered ends as before");
    }

    /// <summary>NOT-55. A question that ended earlier with a class given up is not one the cancellation ended.</summary>
    [Fact]
    public void ACanceledSession_AfterAnEarlierQuestionEnded_AsksNobodyToIgnoreIt()
    {
        var (session, trainer) = Sessions.Published();
        var day = session.Occurrences.Single();
        HandOver(session, trainer, day);
        TrainingSessionPlanningDomainService.RequestReturn(session, trainer, _requester, day.Id, Moments.Now).ShouldBeSuccess();
        TrainingSessionPlanningDomainService.GiveUpClass(session, _colleague, day.Id, Moments.Now).ShouldBeSuccess();
        HandOver(session, trainer, day);

        TrainingSessionPlanningDomainService.Cancel(session, trainer, Cancellations.ByTheTrainer(Moments.Now.AddDays(1))).ShouldBeSuccess();

        FreedColleagues.ClassesTheyWereToTeach(session).Should().Equal(day);
        FreedColleagues.WereAskedBack(session, day.Id).Should().BeFalse();
    }

    /// <summary>SES-38. Nobody covers the class given up, so it is postponed at its start and not a tick before.</summary>
    [Fact]
    public void AClassGivenUp_ThatNobodyCovers_IsPostponedAtItsStart()
    {
        var (session, trainer) = Sessions.Published();
        var day = session.Occurrences.Single();
        HandOver(session, trainer, day);
        TrainingSessionPlanningDomainService.GiveUpClass(session, _colleague, day.Id, Moments.Now).ShouldBeSuccess();

        session.ExpireReplacements(day.Schedule.StartsAt.AddTicks(-1)).ShouldBeSuccess();
        day.Should().BeEquivalentTo(new { NeedsReplacement = true, AwaitsNewDate = false });

        session.ExpireReplacements(day.Schedule.StartsAt).ShouldBeSuccess();
        day.AwaitsNewDate.Should().BeTrue();
    }

    /// <summary>
    /// SES-36, SES-38. The trainer takes back the absence of a class given up only if their own calendar allows,
    /// and their time is reserved again.
    /// </summary>
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void TakeBackAbsence_OfAClassGivenUp_NeedsAFreeCalendar(bool busy)
    {
        var (session, trainer) = Sessions.Published();
        var day = session.Occurrences.Single();
        HandOver(session, trainer, day);
        TrainingSessionPlanningDomainService.GiveUpClass(session, _colleague, day.Id, Moments.Now).ShouldBeSuccess();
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

    /// <summary>
    /// SES-35, SES-38. A class given up is in nobody's calendar, so the session keeps its schedule, even after
    /// another colleague declined, until the trainer teaches it again.
    /// </summary>
    [Fact]
    public void AClassGivenUp_HoldsTheSessionUntilTheTrainerTakesItBack()
    {
        var (session, trainer) = Sessions.Published();
        var day = session.Occurrences.Single();
        HandOver(session, trainer, day);
        TrainingSessionPlanningDomainService.GiveUpClass(session, _colleague, day.Id, Moments.Now).ShouldBeSuccess();
        session.Unpublish(Moments.Now).ShouldContainError(TrainingSessionErrorCodes.InvalidReplacement);

        TrainingSessionPlanningDomainService.ProposeReplacement(session, _other, _requester, [day.Id], Moments.Now).ShouldBeSuccess();
        Answer(session, trainer, _other, accept: false).ShouldBeSuccess();
        session.Unpublish(Moments.Now).ShouldContainError(TrainingSessionErrorCodes.InvalidReplacement);

        TrainingSessionPlanningDomainService.TakeBackAbsence(session, trainer, day.Id, Moments.Now).ShouldBeSuccess();
        session.Unpublish(Moments.Now).ShouldBeSuccess();
        trainer.Commitments.Single().TrainingOccurrenceId.Should().Be(day.Id);
    }

    /// <summary>
    /// SES-38, ENR-44. The colleague gives up one of the two classes of the same request and keeps the other.
    /// Their authority over the participants follows the classes they still hold.
    /// </summary>
    /// <param name="first">Whether they give up the first class, rather than the second.</param>
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void GiveUpClass_OneOfTwo_KeepsTheOtherAndItsAuthority(bool first)
    {
        var (session, trainer) = Sessions.PublishedOverTwoDays();
        var days = Days(session);
        HandOver(session, trainer, days);
        var (givenUp, kept) = first ? (days[0], days[1]) : (days[1], days[0]);

        TrainingSessionPlanningDomainService.GiveUpClass(session, _colleague, givenUp.Id, Moments.Now).ShouldBeSuccess();

        givenUp.ReplacementTrainerId.Should().BeNull();
        kept.Should().BeEquivalentTo(new { ReplacementTrainerId = _colleague.Id, NeedsReplacement = false });
        _colleague.Commitments.Should().ContainSingle().Which.TrainingOccurrenceId.Should().Be(kept.Id);
        DisciplineAuthority.CanAct(session, _colleague.Id, days[0].Schedule.StartsAt).Should().Be(!first);
        DisciplineAuthority.CanAct(session, _colleague.Id, days[0].Schedule.EndsAt).Should().BeFalse("no class of theirs is on either side");
        DisciplineAuthority.CanAct(session, _colleague.Id, days[1].Schedule.StartsAt).Should().Be(first);
        TrainingSessionPlanningDomainService.ProposeReplacement(session, _other, _requester, [givenUp.Id], Moments.Now).ShouldBeSuccess();
        TrainingSessionPlanningDomainService.ProposeReplacement(session, _other, _requester, [kept.Id], Moments.Now)
            .ShouldContainError(TrainingSessionErrorCodes.HeldByAColleague);
    }

    /// <summary>SES-38. A colleague who was suspended holds nothing, so the trainer may ask another one as before.</summary>
    [Fact]
    public void ProposeReplacement_AfterTheColleagueWasWithdrawn_Succeeds()
    {
        var (session, trainer) = Sessions.Published();
        var day = session.Occurrences.Single();
        HandOver(session, trainer, day);
        TrainingSessionPlanningDomainService.WithdrawSubstitute(session, _colleague, Moments.Now).ShouldBeSuccess();

        TrainingSessionPlanningDomainService.ProposeReplacement(session, _other, _requester, [day.Id], Moments.Now).ShouldBeSuccess();
    }

    private static TrainingOccurrence[] Days(TrainingSession session)
        => [.. session.Occurrences.OrderBy(item => item.Schedule.StartsAt)];

    private static IEnumerable<TrainerReplacementChangedDomainEvent> Facts(TrainingSession session)
        => session.DomainEvents.OfType<TrainerReplacementChangedDomainEvent>();

    private static void Occupy(TrainerCalendar calendar, TrainingOccurrence day)
        => TrainingSessionPlanningDomainService.PlanOccurrence(Sessions.DraftFor(calendar).Session, calendar,
            TrainingOccurrenceId.Generate(), day.Schedule, Moments.Now).ShouldBeSuccess();

    private void HandOver(TrainingSession session, TrainerCalendar trainer, params TrainingOccurrence[] days)
    {
        TrainingSessionPlanningDomainService.ProposeReplacement(
            session, _colleague, _requester, [.. days.Select(day => day.Id)], Moments.Now).ShouldBeSuccess();
        Answer(session, trainer, _colleague, accept: true).ShouldBeSuccess();
    }

    private Result Answer(TrainingSession session, TrainerCalendar trainer, TrainerCalendar answering, bool accept)
        => TrainingSessionPlanningDomainService.AnswerReplacement(session, answering, session.Replacements.Last().Id, accept, true,
            new Dictionary<TrainerId, TrainerCalendar> { [trainer.Id] = trainer, [_colleague.Id] = _colleague }, Moments.Now, UserId.Generate());
}
