using AwesomeAssertions;
using TrainingHub.Shared.Common.Errors;
using TrainingHub.Shared.Common.Results;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.AttendanceSheetAggregate;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.EnrollmentAggregate;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.EnrollmentAggregate.DomainEvents;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.EnrollmentAggregate.ValueObjects;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.TrainerCalendarAggregate;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.TrainingSessionAggregate;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.TrainingSessionAggregate.ValueObjects;
using TrainingHub.Shared.Scheduling.Domain.Tests.Helpers;
using Xunit;

namespace TrainingHub.Shared.Scheduling.Domain.Tests.Aggregates.EnrollmentAggregate;

/// <summary>
/// ENR-67 to ENR-73. A participant misses some occurrences by agreement, keeps every seat and comes
/// back for a named one (ADR 0199).
/// </summary>
public sealed class ParticipationBreakTests
{
    private static readonly DateTimeOffset Asked = Moments.Now.AddDays(1);

    private readonly TrainingSession _session;
    private readonly TrainerCalendar _calendar;
    private readonly Enrollment _enrollment;
    private readonly TrainingOccurrence[] _days;

    /// <summary>One participant enrolled in a session of five weekly classes.</summary>
    public ParticipationBreakTests()
    {
        (_session, _calendar) = Sessions.PublishedWeekly();
        _enrollment = EnrollmentDomainService.EnrollAsync(_session, EnrollmentId.Generate(), UserId.Generate(), null,
                DeliveryChoice.Onsite, new ParticipantVerifications(), new EnrollmentQuestions(), Moments.Now)
            .GetAwaiter().GetResult().ShouldBeSuccess();
        _days = [.. _session.Occurrences.OrderBy(day => day.Schedule.StartsAt)];
        _enrollment.ClearDomainEvents();
    }

    private ParticipationBreak Last => _enrollment.ParticipationBreaks.Last();

    /// <summary>A request is recorded and announced, and changes nothing else.</summary>
    [Fact]
    public void Request_IsAnnounced_AndChangesNothingBeforeApproval()
    {
        Request([1, 2], 3).ShouldBeSuccess();

        var asked = _enrollment.ParticipationBreaks.Should().ContainSingle().Subject;
        asked.Occurrences.Select(missed => missed.TrainingOccurrenceId).Should().Equal(_days[1].Id, _days[2].Id);
        asked.ReturnOccurrence.Should().Be(Shown(3));
        Status(Asked).Should().Be(ParticipationBreakStatus.Requested);
        asked.Covers(_days[1].Id).Should().BeFalse("nothing changes before the trainer approves it");
        _enrollment.Status.Should().Be(EnrollmentStatus.Confirmed);
        _enrollment.DomainEvents.Should().ContainSingle().Which.Should().Be(
            new ParticipationBreakRequestedDomainEvent(_enrollment.Id, _session.Id, _enrollment.Participant, asked));
        SheetOf(1).Entries.Should().ContainSingle("the participant is still expected");
    }

    /// <summary>An approval covers the chosen occurrences alone and keeps every seat.</summary>
    [Fact]
    public void Approval_CoversTheChosenClasses_AndKeepsEverySeat()
    {
        Request([1, 2], 3).ShouldBeSuccess();
        _enrollment.ClearDomainEvents();

        Decide(true).ShouldBeSuccess();

        _days.Select(day => Last.Covers(day.Id)).Should().Equal(false, true, true, false, false);
        _days.Should().OnlyContain(day => day.Occupancy.Total == 1, "a break never gives a seat back");
        _session.Occupancy.Total.Should().Be(1);
        _enrollment.Status.Should().Be(EnrollmentStatus.Confirmed);
        Last.Decision.Should().Be(BreakDecision.Create(_session.TrainerId, Asked, Asked, true).ShouldBeSuccess());
        _enrollment.DomainEvents.Should().ContainSingle().Which.Should().BeOfType<ParticipationBreakDecidedDomainEvent>();
        Decide(true).ShouldContainError(EnrollmentErrorCodes.BreakChanged);
    }

    /// <summary>A refusal leaves the participant expected everywhere, and they may ask again.</summary>
    [Fact]
    public void Refusal_ChangesNothing_AndLeavesRoomForAnotherRequest()
    {
        Request([1], 2).ShouldBeSuccess();
        Decide(false).ShouldBeSuccess();

        Status(Asked).Should().Be(ParticipationBreakStatus.Refused);
        Last.Covers(_days[1].Id).Should().BeFalse();
        Request([2], 3, Asked.AddHours(1)).ShouldBeSuccess();
        _enrollment.ParticipationBreaks.Should().HaveCount(2);
    }

    /// <summary>Only the trainer responsible for the session answers, and only the request they read.</summary>
    [Fact]
    public void Decision_ByAnotherTrainerOrOnAnotherRequest_IsRefused()
    {
        Decide(true, requestedAt: Asked).ShouldContainError(EnrollmentErrorCodes.BreakChanged);
        Request([1], 2).ShouldBeSuccess();
        _enrollment.ClearDomainEvents();

        EnrollmentDomainService.DecideBreak(_session, _enrollment, TrainerId.Generate(), Asked, true, Asked)
            .ShouldContainError(EnrollmentErrorCodes.NotAuthorized);
        Decide(true, requestedAt: Asked.AddTicks(1)).ShouldContainError(EnrollmentErrorCodes.BreakChanged);

        Last.IsPending.Should().BeTrue();
        _enrollment.DomainEvents.Should().BeEmpty();
    }

    /// <summary>
    /// A break leaves the first class out, names every class until the return, and always ends with one.
    /// </summary>
    [Theory]
    [InlineData(new[] { 0, 1 }, 2)]
    [InlineData(new[] { 1, 3 }, 4)]
    [InlineData(new[] { 1 }, 3)]
    [InlineData(new[] { 2 }, 1)]
    [InlineData(new[] { 2 }, 2)]
    [InlineData(new[] { 1, 1 }, 2)]
    [InlineData(new int[0], 2)]
    public void Request_ThatIsNoInterruptionWithAReturn_IsRefused(int[] missed, int back)
        => Unchanged(Request(missed, back), EnrollmentErrorCodes.InvalidBreak);

    /// <summary>The first class of the session may not be missed, but any later one may once it has begun.</summary>
    [Fact]
    public void Request_OnceTheSessionBegan_MayCoverTheNextClass()
        => Request([1, 2, 3], 4, _days[0].Schedule.StartsAt).ShouldBeSuccess();

    /// <summary>No occurrence of a break may have reached its start, exclusive.</summary>
    [Theory]
    [InlineData(-1, true)]
    [InlineData(0, false)]
    [InlineData(1, false)]
    public void Request_AroundTheFirstMissedStart_IsRefusedFromThatInstant(int ticks, bool accepted)
    {
        var result = Request([1], 2, _days[1].Schedule.StartsAt.AddTicks(ticks));

        if (accepted)
        {
            result.ShouldBeSuccess();
        }
        else
        {
            Unchanged(result, TrainingSessionErrorCodes.OccurrenceStarted);
        }
    }

    /// <summary>A trainer who answers from the first missed start can no longer approve, and may still refuse.</summary>
    [Fact]
    public void Decision_AfterTheFirstMissedStart_CannotApprove()
    {
        Request([1, 2], 3).ShouldBeSuccess();
        var started = _days[1].Schedule.StartsAt;

        Decide(true, started).ShouldContainError(TrainingSessionErrorCodes.OccurrenceStarted);
        Last.IsPending.Should().BeTrue();
        Status(started.AddTicks(-1)).Should().Be(ParticipationBreakStatus.Requested);
        Status(started).Should().Be(ParticipationBreakStatus.Lapsed);
        Decide(false, started).ShouldBeSuccess();
    }

    /// <summary>A lapsed request gives way to a new one, and is closed by it.</summary>
    [Fact]
    public void Request_AfterALapsedOne_ReplacesIt()
    {
        Request([1], 2).ShouldBeSuccess();
        Unchanged(Request([2], 3, Asked.AddHours(1)), EnrollmentErrorCodes.BreakAlreadyOpen, breaks: 1, events: 1);

        var later = _days[1].Schedule.StartsAt;
        Request([2], 3, later).ShouldBeSuccess();

        _enrollment.ParticipationBreaks.Select(taken => taken.IsPending).Should().Equal(false, true);
        _enrollment.ParticipationBreaks.First().EndedAt.Should().Be(later);
    }

    /// <summary>One break is open at a time, until its last class begins.</summary>
    [Fact]
    public void Request_WhileOnBreak_IsRefusedUntilItsLastClassBegins()
    {
        Approve([1], 2);
        Status(_days[1].Schedule.StartsAt.AddTicks(-1)).Should().Be(ParticipationBreakStatus.Approved);

        Request([3], 4, _days[1].Schedule.StartsAt.AddTicks(-1)).ShouldContainError(EnrollmentErrorCodes.BreakAlreadyOpen);
        Request([3], 4, _days[1].Schedule.StartsAt).ShouldBeSuccess();
        _enrollment.ParticipationBreaks.First().EndedAt.Should().BeNull("a break taken to its end was not interrupted");
    }

    /// <summary>A date changed since the participant or the trainer read it is refused, and nothing is recorded.</summary>
    [Fact]
    public void AMovedClass_MakesTheRequestAndItsApprovalStale()
    {
        Request([1, 2], 3).ShouldBeSuccess();
        var shown = Shown(3);
        Move(3, 52).ShouldBeSuccess();

        Decide(true).ShouldContainError(EnrollmentErrorCodes.BreakChanged);
        Last.IsPending.Should().BeTrue();
        Decide(false).ShouldBeSuccess();
        EnrollmentDomainService.RequestBreak(_session, _enrollment, [Shown(1), Shown(2)], shown, Asked.AddHours(1))
            .ShouldContainError(EnrollmentErrorCodes.BreakChanged);
        _enrollment.ParticipationBreaks.Should().ContainSingle();
    }

    /// <summary>A class without a date, canceled, declined or unknown cannot be part of a break.</summary>
    [Fact]
    public void Request_WithAClassNobodyCanAttend_IsRefused()
    {
        var canceled = Shown(1);
        TrainingSessionPlanningDomainService.CancelOccurrence(
            _session, _calendar, _days[1].Id, Cancellations.ByTheTrainer(Moments.Now), []).ShouldBeSuccess();
        Unchanged(RequestShown([canceled], Shown(2)), EnrollmentErrorCodes.BreakChanged);
        Unchanged(RequestShown([BreakOccurrence.Create(TrainingOccurrenceId.Generate(), Shown(2).StartsAt).ShouldBeSuccess()], Shown(3)),
            TrainingSessionErrorCodes.UnknownOccurrence);

        var postponed = Shown(2);
        TrainingSessionPlanningDomainService.PostponeWithoutDate(_session, _calendar, _days[2].Id, Moments.Now).ShouldBeSuccess();
        Unchanged(RequestShown([postponed], Shown(3)), EnrollmentErrorCodes.BreakChanged);

        Move(3, 52).ShouldBeSuccess();
        EnrollmentDomainService.DeclineOccurrence(_session, _enrollment, _days[3].Id, _days[3].Schedule.StartsAt, Asked).ShouldBeSuccess();
        RequestShown([Shown(3)], Shown(4)).ShouldContainError(EnrollmentErrorCodes.OccurrenceDeclined);
        _enrollment.ParticipationBreaks.Should().BeEmpty();
    }

    /// <summary>
    /// The break follows the class, not its date: moved after the return, it is still missed, and a class
    /// moved into the period is still attended.
    /// </summary>
    [Fact]
    public void ApprovedBreak_FollowsItsClassesWhenTheyMove()
    {
        Approve([1, 2], 3);

        Move(1, 60).ShouldBeSuccess();
        Move(4, 45).ShouldBeSuccess();

        Last.Covers(_days[1].Id).Should().BeTrue();
        Last.Covers(_days[4].Id).Should().BeFalse();
        Status(_days[2].Schedule.StartsAt).Should().Be(ParticipationBreakStatus.Approved, "the moved class is still ahead");
    }

    /// <summary>A participant on break is on no sheet, neither present nor absent, and another class lists them.</summary>
    [Fact]
    public void ApprovedBreak_TakesTheParticipantOffTheSheetsOfItsClasses()
    {
        Approve([1, 2], 3);

        SheetOf(1).Entries.Should().BeEmpty();
        SheetOf(3).Entries.Should().ContainSingle();
    }

    /// <summary>The seat waits as it was, no absence is reported, and the class may still be declined.</summary>
    [Fact]
    public void ApprovedBreak_FreezesTheSeatAndTheAbsence()
    {
        var starts = _days[1].Schedule.StartsAt;
        _enrollment.ChangeAbsence(_session, _days[1].Id, _enrollment.Participant, false, starts.AddDays(-1)).ShouldBeSuccess();
        Approve([1], 2);

        _enrollment.AbsenceReports.Should().BeEmpty("nobody expects them there any longer");
        _enrollment.ChangeAbsence(_session, _days[1].Id, _enrollment.Participant, false, starts.AddDays(-1))
            .ShouldContainError(EnrollmentErrorCodes.InvalidAbsence);
        EnrollmentDomainService.ChangeSeat(_session, _enrollment, _days[1].Id, DeliveryChoice.Remote, Asked)
            .ShouldContainError(EnrollmentErrorCodes.OnBreak);
        _days[1].Occupancy.Onsite.Should().Be(1);

        EnrollmentDomainService.ReturnFromBreak(_session, _enrollment, Asked).ShouldBeSuccess();
        EnrollmentDomainService.ChangeSeat(_session, _enrollment, _days[1].Id, DeliveryChoice.Remote, Asked).ShouldBeSuccess();
    }

    /// <summary>Returning gives back only the classes yet to begin, once, and announces it once.</summary>
    [Fact]
    public void Return_GivesBackTheClassesNotBegun_Once()
    {
        Approve([1, 2, 3], 4);
        _enrollment.ClearDomainEvents();
        var now = _days[1].Schedule.StartsAt;

        EnrollmentDomainService.ReturnFromBreak(_session, _enrollment, now).ShouldBeSuccess();
        EnrollmentDomainService.ReturnFromBreak(_session, _enrollment, now.AddMinutes(1)).ShouldBeSuccess();

        Last.RestoredOccurrences.Should().BeEquivalentTo([_days[2].Id, _days[3].Id]);
        Last.EndedAt.Should().Be(now);
        _days.Select(day => Last.Covers(day.Id)).Should().Equal(false, true, false, false, false);
        Status(now).Should().Be(ParticipationBreakStatus.Ended);
        _enrollment.DomainEvents.Should().ContainSingle().Which.Should().BeOfType<ParticipantReturnedFromBreakDomainEvent>();
    }

    /// <summary>Returning after the last missed class changes nothing, and without a break it is refused.</summary>
    [Fact]
    public void Return_WithNothingToGiveBack_ChangesNothing()
    {
        EnrollmentDomainService.ReturnFromBreak(_session, _enrollment, Asked).ShouldContainError(EnrollmentErrorCodes.BreakChanged);
        Approve([1], 2);
        _enrollment.ClearDomainEvents();

        EnrollmentDomainService.ReturnFromBreak(_session, _enrollment, _days[1].Schedule.StartsAt).ShouldBeSuccess();

        Last.EndedAt.Should().BeNull();
        _enrollment.DomainEvents.Should().BeEmpty();
    }

    /// <summary>A pending request is taken back once and without a notice, and an answered one no longer is.</summary>
    [Fact]
    public void Retract_APendingRequest_ClosesItOnce()
    {
        EnrollmentDomainService.RetractBreak(_session, _enrollment, Asked).ShouldContainError(EnrollmentErrorCodes.BreakChanged);
        Request([1], 2).ShouldBeSuccess();
        _enrollment.ClearDomainEvents();

        EnrollmentDomainService.RetractBreak(_session, _enrollment, Asked.AddHours(1)).ShouldBeSuccess();
        EnrollmentDomainService.RetractBreak(_session, _enrollment, Asked.AddHours(2)).ShouldBeSuccess();

        Last.EndedAt.Should().Be(Asked.AddHours(1));
        Status(Asked).Should().Be(ParticipationBreakStatus.Retracted);
        _enrollment.DomainEvents.Should().BeEmpty();
        Decide(true).ShouldContainError(EnrollmentErrorCodes.BreakChanged);
        Request([1], 2, Asked.AddHours(3)).ShouldBeSuccess();
        Decide(true, Asked.AddHours(3), Asked.AddHours(3)).ShouldBeSuccess();
        EnrollmentDomainService.RetractBreak(_session, _enrollment, Asked.AddHours(4)).ShouldContainError(EnrollmentErrorCodes.BreakChanged);
    }

    /// <summary>
    /// The end of the enrollment closes the break, and keeps what was already missed.
    /// Nothing can be done with it afterwards.
    /// </summary>
    [Theory]
    [InlineData("Withdraw")]
    [InlineData("Refuse")]
    [InlineData("Leave")]
    [InlineData("Cancel")]
    [InlineData("Exclude")]
    public void EndingTheEnrollment_ClosesTheBreak(string how)
    {
        Approve([1, 2], 3);
        _enrollment.ClearDomainEvents();
        var underWay = _days[1].Schedule.StartsAt;
        var now = how is "Withdraw" or "Refuse" ? Asked : underWay;

        End(how, now).ShouldBeSuccess();

        Last.EndedAt.Should().Be(now);
        Last.Covers(_days[1].Id).Should().Be(now == underWay, "a class already missed stays missed");
        Last.Covers(_days[2].Id).Should().BeFalse();
        _enrollment.DomainEvents.Should().NotContain(raised => raised is ParticipantReturnedFromBreakDomainEvent);
        if (how != "Cancel")
        {
            _days[2].Occupancy.Total.Should().Be(how == "Exclude" ? 1 : 0, "an exclusion gives no seat back");
            EnrollmentDomainService.ReturnFromBreak(_session, _enrollment, now).ShouldContainError(EnrollmentErrorCodes.NotActive);
        }
    }

    /// <summary>A request nobody answered ends with the enrollment too.</summary>
    [Fact]
    public void EndingTheEnrollment_ClosesAPendingRequest()
    {
        Request([1], 2).ShouldBeSuccess();

        End("Withdraw", Asked).ShouldBeSuccess();

        Status(Asked).Should().Be(ParticipationBreakStatus.Retracted);
        Decide(true).ShouldContainError(EnrollmentErrorCodes.NotActive);
    }

    /// <summary>Correcting an exclusion gives the seats back, and revives no break.</summary>
    [Fact]
    public void Reinstatement_RevivesNoBreak()
    {
        Approve([1, 2], 3);
        var now = _days[0].Schedule.StartsAt;
        End("Exclude", now).ShouldBeSuccess();

        EnrollmentDomainService.Reinstate(_session, _enrollment, UserId.Generate(), true, now.AddHours(1),
                Justifications.Of("Recorded in error."))
            .ShouldBeSuccess();

        _enrollment.Status.Should().Be(EnrollmentStatus.Confirmed);
        Last.Covers(_days[1].Id).Should().BeFalse();
        Status(now).Should().Be(ParticipationBreakStatus.Ended);
    }

    /// <summary>A canceled session, an ended enrollment and another session's enrollment take no break.</summary>
    [Fact]
    public void Request_WithNoSeatToKeep_IsRefused()
    {
        var (other, _) = Sessions.Published();
        var foreign = () => EnrollmentDomainService.RequestBreak(other, _enrollment, [Shown(1)], Shown(2), Asked);
        foreign.Should().Throw<ArgumentException>();
        End("Withdraw", Asked).ShouldBeSuccess();

        Request([1], 2).ShouldContainError(EnrollmentErrorCodes.NotActive);
        End("Cancel", Asked);
        Request([1], 2).ShouldContainError(TrainingSessionErrorCodes.Canceled);
    }

    /// <summary>A break rebuilt from storage obeys the order in which it can have happened.</summary>
    [Fact]
    public void Create_RefusesAnImpossibleHistory()
    {
        var refused = BreakDecision.Create(_session.TrainerId, Asked, Asked, false).ShouldBeSuccess();
        var approved = BreakDecision.Create(_session.TrainerId, Asked, Asked, true).ShouldBeSuccess();

        var tooEarly = BreakDecision.Create(_session.TrainerId, Asked.AddTicks(-1), Asked.AddTicks(-1), true).ShouldBeSuccess();
        BreakDecision.Create(_session.TrainerId, Asked, Asked.AddTicks(-1), true).ShouldContainError(EnrollmentErrorCodes.InvalidBreak);
        BreakOccurrence.Create(_days[1].Id, default).ShouldContainError(EnrollmentErrorCodes.InvalidBreak);
        Create(decision: tooEarly).ShouldContainError(EnrollmentErrorCodes.InvalidBreak);
        Create(decision: refused, endedAt: Asked).ShouldContainError(EnrollmentErrorCodes.InvalidBreak);
        Create(endedAt: Asked.AddTicks(-1)).ShouldContainError(EnrollmentErrorCodes.InvalidBreak);
        Create(decision: approved, restored: [_days[1].Id]).ShouldContainError(EnrollmentErrorCodes.InvalidBreak);
        Create(decision: approved, endedAt: Asked, restored: [_days[4].Id]).ShouldContainError(EnrollmentErrorCodes.InvalidBreak);
        Create(decision: approved, endedAt: Asked, restored: [_days[1].Id]).ShouldBeSuccess();

        Result<ParticipationBreak> Create(
            BreakDecision? decision = null, DateTimeOffset? endedAt = null, TrainingOccurrenceId[]? restored = null)
            => ParticipationBreak.Create([Shown(1)], Shown(2), Asked, decision, endedAt, restored);
    }

    private Result End(string how, DateTimeOffset now) => how switch
    {
        "Withdraw" => EnrollmentDomainService.Withdraw(_session, _enrollment, now),
        "Refuse" => EnrollmentDomainService.Refuse(_session, _enrollment,
            ConductMotive.Create("Other", "Not eligible.").ShouldBeSuccess(), now),
        "Leave" => EnrollmentDomainService.Leave(_session, _enrollment, now),
        "Exclude" => EnrollmentDomainService.Exclude(_session, _enrollment, UserId.Generate(), _session.TrainerId, false,
            ExclusionMotive.Create("Theft", "Explained at the meeting").ShouldBeSuccess(), now),
        _ => TrainingSessionPlanningDomainService.Cancel(_session, _calendar, Cancellations.ByTheTrainer(now))
            .Bind(() => EnrollmentDomainService.CancelWithItsSession(_session, _enrollment))
    };

    private void Approve(int[] missed, int back)
    {
        Request(missed, back).ShouldBeSuccess();
        Decide(true).ShouldBeSuccess();
    }

    private void Unchanged(Result result, ErrorCode errorCode, int breaks = 0, int events = 0)
    {
        result.ShouldContainError(errorCode);
        _enrollment.ParticipationBreaks.Should().HaveCount(breaks);
        _enrollment.DomainEvents.Should().HaveCount(events);
    }

    private Result Request(int[] missed, int back, DateTimeOffset? now = null)
        => RequestShown([.. missed.Select(Shown)], Shown(back), now);

    private Result RequestShown(BreakOccurrence[] missed, BreakOccurrence back, DateTimeOffset? now = null)
        => EnrollmentDomainService.RequestBreak(_session, _enrollment, missed, back, now ?? Asked);

    private Result Decide(bool approved, DateTimeOffset? now = null, DateTimeOffset? requestedAt = null)
        => EnrollmentDomainService.DecideBreak(_session, _enrollment, _session.TrainerId, requestedAt ?? Asked, approved, now ?? Asked);

    private BreakOccurrence Shown(int day) => BreakOccurrence.Create(_days[day].Id, _days[day].Schedule.StartsAt).ShouldBeSuccess();

    private ParticipationBreakStatus Status(DateTimeOffset now) => Last.StatusWith(ParticipationBreak.YetToBeginIn(_session, now));

    private AttendanceSheet SheetOf(int day)
        => AttendanceSheet.Open(_session, _days[day].Id, [_enrollment], _days[day].Schedule.StartsAt).ShouldBeSuccess();

    private Result Move(int day, int toDay)
        => TrainingSessionPlanningDomainService.RescheduleOccurrence(_session, _calendar, _days[day].Id,
            Moments.ScheduleIn(toDay), RescheduleReason.Planned, UserId.Generate(), Moments.Now.AddMinutes(1));
}
