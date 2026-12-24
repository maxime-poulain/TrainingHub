using AwesomeAssertions;
using TrainingHub.Shared.Common.Errors;
using TrainingHub.Shared.Common.Results;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.AttendanceSheetAggregate;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.AttendanceSheetAggregate.DomainEvents;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.AttendanceSheetAggregate.ValueObjects;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.EnrollmentAggregate;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.EnrollmentAggregate.DomainEvents;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.EnrollmentAggregate.ValueObjects;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.FeedbackSurveyAggregate;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.MakeUpAggregate;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.MakeUpAggregate.DomainEvents;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.MakeUpAggregate.ValueObjects;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.TrainerCalendarAggregate;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.TrainingSessionAggregate;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.TrainingSessionAggregate.ValueObjects;
using TrainingHub.Shared.Scheduling.Domain.Tests.Helpers;
using Xunit;

namespace TrainingHub.Shared.Scheduling.Domain.Tests.Aggregates;

/// <summary>
/// ENR-74 to ENR-84. A participant catches up on one class they missed, in one class of another session
/// of the same training (ADR 0200).
/// </summary>
public sealed partial class MakeUpTests
{
    private readonly TrainingSession _session;
    private readonly Enrollment _enrollment;
    private readonly TrainingOccurrence _missed;
    private readonly AttendanceSheet _sheet;
    private readonly DateTimeOffset _asked;

    /// <summary>One participant who reported their absence from the first class of their session, which was given without them.</summary>
    public MakeUpTests()
    {
        _session = Sessions.PublishedWeekly(2).Session;
        _enrollment = Enroll(_session, UserId.Generate());
        _missed = _session.Occurrences.MinBy(day => day.Schedule.StartsAt)!;
        ReportAbsence();
        _sheet = AttendanceSheet.Open(_session, _missed.Id, [_enrollment], _missed.Schedule.StartsAt).ShouldBeSuccess();
        _sheet.RecordMark(_enrollment.Id, AttendanceMark.Absent, UserId.Generate(), _missed.Schedule.StartsAt).ShouldBeSuccess();
        _sheet.Close(_missed.Schedule.EndsAt).ShouldBeSuccess();
        _asked = _missed.Schedule.EndsAt.AddDays(1);
    }

    /// <summary>A request holds no place, names what was missed and tells the trainer.</summary>
    [Fact]
    public async Task Request_OfAnAbsence_AwaitsTheTrainerAndHoldsNoPlace()
    {
        var host = Host();

        var makeUp = (await RequestAsync(wish: host.Session)).ShouldBeSuccess();

        makeUp.Status.Should().Be(MakeUpStatus.Requested);
        makeUp.MissedOccurrenceId.Should().Be(_missed.Id);
        makeUp.Host.Should().Be(HostClass.Create(host.Session.Id, Day(host).Id, Day(host).Schedule.StartsAt).ShouldBeSuccess());
        makeUp.ClosesAt.Should().Be(_missed.Schedule.StartsAt.AddDays(90));
        Step(makeUp).Should().Be(MakeUpStep.Requested);
        Day(host).Occupancy.Should().Be(OccurrenceOccupancy.Empty);
        (await RequestAsync(earlier: [makeUp])).ShouldContainError(MakeUpErrorCodes.AlreadyOpen);
    }

    /// <summary>Only a class given, where the participant is marked absent, can be made up.</summary>
    [Theory]
    [InlineData("Present")]
    [InlineData("Late")]
    [InlineData("NotRecorded")]
    [InlineData("OnBreak")]
    [InlineData("NotGiven")]
    [InlineData("Unsettled")]
    [InlineData("NoSheet")]
    public async Task Request_WithoutARecordedAbsence_IsRefused(string situation)
    {
        var start = _missed.Schedule.StartsAt;
        var sheet = AttendanceSheet.Open(_session, _missed.Id, situation == "OnBreak" ? [] : [_enrollment], start).ShouldBeSuccess();
        if (situation is "Present" or "Late")
        {
            sheet.RecordMark(_enrollment.Id, AttendanceMark.Take(situation).ShouldBeSuccess(), UserId.Generate(), start).ShouldBeSuccess();
        }
        else if (situation is "NotGiven" or "Unsettled")
        {
            sheet.RecordMark(_enrollment.Id, AttendanceMark.Absent, UserId.Generate(), start).ShouldBeSuccess();
        }

        if (situation == "NotGiven")
        {
            sheet.DeclareNotGiven(NotGivenCause.Other, null, _missed.Schedule.EndsAt).ShouldBeSuccess();
        }
        else if (situation != "Unsettled")
        {
            sheet.Close(_missed.Schedule.EndsAt).ShouldBeSuccess();
        }

        (await RequestAsync(sheet: situation == "NoSheet" ? null : sheet, useDefaultSheet: false))
            .ShouldContainError(MakeUpErrorCodes.NotAnAbsence);
    }

    /// <summary>
    /// ENR-74. Whoever said nothing before the class, took their report back or reported another class cannot make
    /// it up, and the refusal leaves the absence as it was.
    /// </summary>
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task Request_OfAnAbsenceNobodyReported_IsRefused(bool anotherClassReported)
    {
        RetractAbsence();
        if (anotherClassReported)
        {
            var next = _session.Occurrences.MaxBy(day => day.Schedule.StartsAt)!;
            _enrollment.ChangeAbsence(_session, next.Id, _enrollment.Participant, false, _missed.Schedule.StartsAt).ShouldBeSuccess();
        }

        (await RequestAsync()).ShouldContainError(MakeUpErrorCodes.AbsenceNotReported);

        _sheet.Entries.Single().Mark.Should().Be(AttendanceMark.Absent);
    }

    /// <summary>ENR-74. The report counts up to the last instant before the class, and can no longer be made from its start on.</summary>
    [Theory]
    [InlineData(-1, true)]
    [InlineData(0, false)]
    public async Task Request_AfterAReportAroundTheStart_NeedsItBeforehand(int ticks, bool inTime)
    {
        RetractAbsence();
        var reportResult = _enrollment.ChangeAbsence(
            _session, _missed.Id, _enrollment.Participant, false, _missed.FirstStart.AddTicks(ticks));

        ExpectOrRefuse(reportResult, inTime, EnrollmentErrorCodes.InvalidAbsence);
        ExpectOrRefuse((await RequestAsync()).Match(_ => Result.Success(), Result.Failure), inTime, MakeUpErrorCodes.AbsenceNotReported);
    }

    /// <summary>ENR-74. Whether administration excused the absence, refused to or was never asked changes nothing.</summary>
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    [InlineData(null)]
    public async Task Request_OfAReportedAbsence_IsAcceptedWhateverItsJustification(bool? accepted)
    {
        RetractAbsence();
        var reported = _missed.Schedule.StartsAt.AddDays(-1);
        _enrollment.ChangeAbsence(_session, _missed.Id, _enrollment.Participant, true, reported).ShouldBeSuccess();
        if (accepted is { } decision)
        {
            _enrollment.ReviewAbsence(_session, _missed.Id, UserId.Generate(), reported, decision, reported).ShouldBeSuccess();
        }

        (await RequestAsync()).ShouldBeSuccess();
    }

    /// <summary>Ninety days after the missed class, nothing can start in time any more.</summary>
    [Theory]
    [InlineData(-1, true)]
    [InlineData(0, false)]
    [InlineData(1, false)]
    public async Task Request_AroundNinetyDays_IsRefusedFromThatInstant(int ticks, bool accepted)
    {
        var result = await RequestAsync(now: _missed.Schedule.StartsAt.AddDays(90).AddTicks(ticks));

        ExpectOrRefuse(result.Match(_ => Result.Success(), Result.Failure), accepted, MakeUpErrorCodes.TooLate);
    }

    /// <summary>A class may start at the ninetieth day exactly, and never later.</summary>
    [Theory]
    [InlineData(0, true)]
    [InlineData(1, false)]
    public async Task Proposal_AroundNinetyDays_AcceptsThatInstantAndNoLater(int minutes, bool accepted)
    {
        var makeUp = (await RequestAsync()).ShouldBeSuccess();
        var host = Host(_missed.Schedule.StartsAt.AddDays(90).AddMinutes(minutes));

        ExpectOrRefuse(await ProposeAsync(host, makeUp), accepted, MakeUpErrorCodes.TooLate);
    }

    /// <summary>The class belongs to another session of the same training, which the participant is not in.</summary>
    [Fact]
    public async Task Proposal_OfAnotherTrainingOrTheirOwnSession_IsRefused()
    {
        var makeUp = (await RequestAsync()).ShouldBeSuccess();
        makeUp.ClearDomainEvents();
        var otherTraining = Host(training: TrainingId.Generate());
        var host = Host();

        (await ProposeAsync(otherTraining, makeUp)).ShouldContainError(MakeUpErrorCodes.InvalidHost);
        (await EnrollmentDomainService.ProposeMakeUpAsync(_session, _missed.Id, makeUp, _enrollment, _session.TrainerId,
            new EnrollmentQuestions(), _asked)).ShouldContainError(MakeUpErrorCodes.InvalidHost);
        (await EnrollmentDomainService.ProposeMakeUpAsync(host.Session, Day(host).Id, makeUp, _enrollment, host.Session.TrainerId,
            new EnrollmentQuestions(holdsASeat: true), _asked)).ShouldContainError(MakeUpErrorCodes.InvalidHost);
        (await EnrollmentDomainService.ProposeMakeUpAsync(host.Session, Day(host).Id, makeUp, _enrollment, TrainerId.Generate(),
            new EnrollmentQuestions(), _asked)).ShouldContainError(EnrollmentErrorCodes.NotAuthorized);

        makeUp.Status.Should().Be(MakeUpStatus.Requested);
        makeUp.DomainEvents.Should().BeEmpty();
    }

    /// <summary>The participant has three days, and never past the start of the class.</summary>
    [Theory]
    [InlineData(120, 72)]
    [InlineData(48, 48)]
    [InlineData(5, 5)]
    public async Task Proposal_HoldsThePlaceForThreeDays_AndNeverPastTheStart(int hoursBeforeStart, int hoursToConfirm)
    {
        var makeUp = (await RequestAsync()).ShouldBeSuccess();
        var host = Host(_asked.AddHours(hoursBeforeStart));

        (await ProposeAsync(host, makeUp)).ShouldBeSuccess();

        makeUp.Status.Should().Be(MakeUpStatus.Proposed);
        makeUp.ConfirmBy.Should().Be(_asked.AddHours(hoursToConfirm));
        Step(makeUp).Should().Be(MakeUpStep.Proposed);
        Day(host).Occupancy.Onsite.Should().Be(1, "the place is held until the participant answers");
        (await ProposeAsync(host, makeUp)).ShouldContainError(MakeUpErrorCodes.Changed);
        EnrollmentDomainService.RefuseMakeUp(host.Session, makeUp, _asked).ShouldContainError(MakeUpErrorCodes.Changed);
        Day(host).Occupancy.Onsite.Should().Be(1);
    }

    /// <summary>The place is taken for that date only, and the host session counts nobody more.</summary>
    [Fact]
    public async Task Confirmation_TakesAPlaceOnThatDateOnly()
    {
        var host = Host();
        TrainingSessionPlanningDomainService.PlanOccurrence(host.Session, host.Calendar, TrainingOccurrenceId.Generate(),
            Moments.ScheduleIn(days: 45), Moments.Now).ShouldBeSuccess();
        var makeUp = await ProposedAsync(host);

        (await ConfirmAsync(host, makeUp)).ShouldBeSuccess();

        makeUp.Status.Should().Be(MakeUpStatus.Booked);
        makeUp.Seat.Should().Be(DeliveryChoice.Onsite);
        makeUp.ConfirmBy.Should().BeNull();
        Step(makeUp).Should().Be(MakeUpStep.Booked);
        host.Session.Occurrences.OrderBy(day => day.Schedule.StartsAt).Select(day => day.Occupancy.Onsite).Should().Equal(1, 0);
        host.Session.Occupancy.Should().Be(SeatOccupancy.Empty);
        host.Session.HasEverHadAnEnrollment.Should().BeFalse();
        _enrollment.Status.Should().Be(EnrollmentStatus.Confirmed);
        _sheet.Entries.Single().Mark.Should().Be(AttendanceMark.Absent);
    }

    /// <summary>The deadline is exclusive, and an expired proposal goes back to the trainer.</summary>
    [Theory]
    [InlineData(-1, true)]
    [InlineData(0, false)]
    [InlineData(1, false)]
    public async Task Confirmation_AroundTheDeadline_IsRefusedFromThatInstant(int ticks, bool accepted)
    {
        var host = Host();
        var makeUp = await ProposedAsync(host);
        var now = _asked.AddDays(3).AddTicks(ticks);

        ExpectOrRefuse(await ConfirmAsync(host, makeUp, now: now), accepted, MakeUpErrorCodes.ProposalExpired);

        makeUp.Status.At(makeUp.ConfirmBy, makeUp.ClosesAt, now).Should().Be(accepted ? MakeUpStatus.Booked : MakeUpStatus.Requested);
        Day(host).Occupancy.Total.Should().Be(1);
        if (!accepted)
        {
            EnrollmentDomainService.RefuseMakeUp(host.Session, makeUp, now).ShouldBeSuccess();
            Step(makeUp).Should().Be(MakeUpStep.Refused);
            Day(host).Occupancy.Should().Be(OccurrenceOccupancy.Empty, "the answer of the trainer gives the lapsed place back");
        }
    }

    /// <summary>Nobody books a class from the instant it starts, nor confirms a date they did not read.</summary>
    [Fact]
    public async Task Confirmation_AtTheStartOrForAnotherDate_ChangesNothing()
    {
        var host = Host(_asked.AddHours(5));
        var makeUp = await ProposedAsync(host);

        (await ConfirmAsync(host, makeUp, now: Day(host).Schedule.StartsAt)).ShouldContainError(TrainingSessionErrorCodes.OccurrenceStarted);
        (await EnrollmentDomainService.ConfirmMakeUpAsync(host.Session, makeUp, _enrollment, [makeUp], [], Day(host).Schedule.StartsAt.AddHours(1),
            DeliveryChoice.Onsite, [], null, new EnrollmentQuestions(), _asked)).ShouldContainError(MakeUpErrorCodes.Changed);

        makeUp.Status.Should().Be(MakeUpStatus.Proposed);
        Day(host).Occupancy.Total.Should().Be(1, "a refused confirmation keeps the place held");
    }

    /// <summary>An overlap refuses the class, and a short trip asks to be accepted first.</summary>
    [Fact]
    public async Task Confirmation_ChecksTheOtherCommitmentsOfTheParticipant()
    {
        var host = Host();
        var makeUp = await ProposedAsync(host);
        var start = Day(host).Schedule.StartsAt;
        var overlapping = Appointment(start.AddHours(1), start.AddHours(2));
        var justBefore = Appointment(start.AddMinutes(-75), start.AddMinutes(-15));

        (await ConfirmAsync(host, makeUp, appointments: [overlapping])).ShouldBeFailure();
        var warning = (await ConfirmAsync(host, makeUp, appointments: [justBefore])).ShouldBeFailure().Single();
        warning.ErrorCode.Should().Be(TrainingSessionErrorCodes.TravelWarning);
        makeUp.Status.Should().Be(MakeUpStatus.Proposed);

        TravelAcknowledgment.TryFrom(warning.Acknowledgment, out var accepted).Should().BeTrue();
        (await ConfirmAsync(host, makeUp, appointments: [justBefore], acknowledgment: accepted)).ShouldBeSuccess();
    }

    /// <summary>A seat reserved for the waiting list is not free, and one given up by a guest is.</summary>
    [Fact]
    public async Task Proposal_NeverTakesAPlaceReservedForTheWaitingList()
    {
        var host = Host(delivery: Deliveries.Onsite(seats: 2));
        Enroll(host.Session, UserId.Generate());
        var participant = Enroll(host.Session, UserId.Generate());
        var waiting = UserId.Generate();
        (await EnrollmentDomainService.JoinWaitingListAsync(host.Session, waiting, null,
            new ParticipantVerifications(), new EnrollmentQuestions(), Moments.Now)).ShouldBeSuccess();
        EnrollmentDomainService.Withdraw(host.Session, participant, _asked).ShouldBeSuccess();
        host.Session.WaitingEntries.Single().ExpiresAt.Should().NotBeNull("the freed seat is offered to the first in line");
        var makeUp = (await RequestAsync()).ShouldBeSuccess();

        (await ProposeAsync(host, makeUp)).ShouldContainError(TrainingSessionErrorCodes.SeatsExhausted);

        makeUp.Status.Should().Be(MakeUpStatus.Requested);
        Day(host).Occupancy.Total.Should().Be(1);
    }

    /// <summary>The place held is kept against whoever comes next, and moving to a remote seat frees it.</summary>
    [Fact]
    public async Task Confirmation_KeepsThePlaceHeld_OrLeavesItForARemoteSeat()
    {
        var host = Host(delivery: Deliveries.Hybrid(onsiteSeats: 1));
        var makeUp = await ProposedAsync(host);
        (await EnrollmentDomainService.EnrollAsync(host.Session, EnrollmentId.Generate(), UserId.Generate(), null, DeliveryChoice.Onsite,
            new ParticipantVerifications(), new EnrollmentQuestions(), Moments.Now)).ShouldContainError(TrainingSessionErrorCodes.SeatsExhausted);

        (await ConfirmAsync(host, makeUp, seat: DeliveryChoice.Remote)).ShouldBeSuccess();

        makeUp.Seat.Should().Be(DeliveryChoice.Remote);
        (Day(host).Occupancy.Onsite, Day(host).Occupancy.OnsiteGuests, Day(host).Occupancy.Remote).Should().Be((0, 0, 1));
        Enroll(host.Session, UserId.Generate());
    }

    /// <summary>A guest holds the last place on that date against a new enrollment and another guest.</summary>
    [Fact]
    public async Task Booking_OfTheLastPlace_RefusesTheNextEnrollment()
    {
        var host = Host(delivery: Deliveries.Onsite(seats: 3));
        Enroll(host.Session, UserId.Generate());
        Enroll(host.Session, UserId.Generate());
        var makeUp = await ProposedAsync(host);
        (await ConfirmAsync(host, makeUp)).ShouldBeSuccess();

        (await EnrollmentDomainService.EnrollAsync(host.Session, EnrollmentId.Generate(), UserId.Generate(), null, DeliveryChoice.Onsite,
            new ParticipantVerifications(), new EnrollmentQuestions(), Moments.Now)).ShouldBeFailure();

        EnrollmentDomainService.CancelMakeUp(host.Session, makeUp, _asked).ShouldBeSuccess();
        Enroll(host.Session, UserId.Generate());
    }

    /// <summary>A place can be given up until the class starts, and the start itself is too late.</summary>
    [Theory]
    [InlineData(-1, true)]
    [InlineData(0, false)]
    public async Task Cancellation_AroundTheStart_GivesThePlaceBackOnlyBefore(int ticks, bool accepted)
    {
        var host = Host();
        var makeUp = await BookedAsync(host);
        var now = Day(host).Schedule.StartsAt.AddTicks(ticks);

        ExpectOrRefuse(EnrollmentDomainService.CancelMakeUp(host.Session, makeUp, now), accepted, MakeUpErrorCodes.ClassStarted);

        makeUp.Status.Should().Be(accepted ? MakeUpStatus.Canceled : MakeUpStatus.Booked);
        Day(host).Occupancy.Total.Should().Be(accepted ? 0 : 1);
        if (accepted)
        {
            EnrollmentDomainService.CancelMakeUp(host.Session, makeUp, now).ShouldBeSuccess();
            Day(host).Occupancy.Total.Should().Be(0, "a repeated cancellation gives nothing back twice");
            (await RequestAsync(earlier: [makeUp])).ShouldBeSuccess();
        }
    }

    /// <summary>A request nobody answered yet leaves without a word, and a proposal tells the trainer.</summary>
    [Fact]
    public async Task Cancellation_BeforeAnyPlace_TellsTheTrainerOnlyOnceTheyAnswered()
    {
        var request = (await RequestAsync()).ShouldBeSuccess();
        request.ClearDomainEvents();
        EnrollmentDomainService.CancelMakeUp(null, request, _asked).ShouldBeSuccess();
        request.DomainEvents.Should().BeEmpty();

        var host = Host();
        var proposal = await ProposedAsync(host);
        EnrollmentDomainService.CancelMakeUp(host.Session, proposal, _asked).ShouldBeSuccess();
        Step(proposal).Should().Be(MakeUpStep.Canceled);

        EnrollmentDomainService.RefuseMakeUp(null, (await RequestAsync()).ShouldBeSuccess(), _asked).ShouldBeSuccess();
        EnrollmentDomainService.CloseMakeUp(null, proposal, _asked).ShouldBeSuccess();
        proposal.Status.Should().Be(MakeUpStatus.Canceled);
    }

    /// <summary>
    /// ENR-83. A moved class keeps the place and asks again for three days, and one moved too far gives it back and goes
    /// back to the trainer.
    /// </summary>
    [Theory]
    [InlineData(20, true)]
    [InlineData(100, false)]
    public async Task MovedClass_NeedsAFreshConfirmation(int daysLater, bool withinTheWindow)
    {
        var host = Host();
        var makeUp = await BookedAsync(host);
        var newStart = Day(host).Schedule.StartsAt.AddDays(daysLater);
        TrainingSessionPlanningDomainService.RescheduleOccurrence(host.Session, host.Calendar, Day(host).Id,
            OccurrenceSchedule.Create(newStart, newStart.AddHours(3)).ShouldBeSuccess(), RescheduleReason.Planned, UserId.Generate(), _asked)
            .ShouldBeSuccess();

        EnrollmentDomainService.MoveMakeUp(host.Session, makeUp, _asked).ShouldBeSuccess();

        Day(host).Occupancy.Total.Should().Be(withinTheWindow ? 1 : 0);
        makeUp.Seat.Should().Be(withinTheWindow ? DeliveryChoice.Onsite : null);
        makeUp.BookedAt.Should().BeNull();
        makeUp.PlaceLostAt.Should().Be(_asked);
        makeUp.Status.Should().Be(withinTheWindow ? MakeUpStatus.Proposed : MakeUpStatus.Requested);
        makeUp.ConfirmBy.Should().Be(withinTheWindow ? _asked.AddDays(3) : null);
        Step(makeUp).Should().Be(withinTheWindow ? MakeUpStep.Moved : MakeUpStep.Reopened);
        if (withinTheWindow)
        {
            (await ConfirmAsync(host, makeUp)).ShouldBeSuccess();
            Day(host).Occupancy.Total.Should().Be(1);
            makeUp.PlaceLostAt.Should().BeNull();
        }
    }

    /// <summary>
    /// Only a proposal nobody confirmed leaves its deadline on an open request. A class lost before that instant
    /// clears it.
    /// </summary>
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task ReopenedRequest_KeepsNoDeadline(bool booked)
    {
        var host = Host();
        var makeUp = booked ? await BookedAsync(host) : await ProposedAsync(host);
        var now = _asked.AddHours(1);

        EnrollmentDomainService.ReopenMakeUp(host.Session, makeUp, now).ShouldBeSuccess();

        makeUp.Status.At(makeUp.ConfirmBy, makeUp.ClosesAt, now).Should().Be(MakeUpStatus.Requested);
        makeUp.ReopenedAt.Should().Be(now);
        makeUp.PlaceLostAt.Should().Be(booked ? now : null, "nobody had confirmed a place to lose");
        makeUp.ConfirmBy.Should().BeNull();
    }

    /// <summary>A class that moves once the time to confirm it has passed revives nothing: the trainer proposes again.</summary>
    [Theory]
    [InlineData(20)]
    [InlineData(100)]
    public async Task LapsedProposal_StaysLapsedWhenItsClassMoves(int daysLater)
    {
        var host = Host();
        var makeUp = await ProposedAsync(host);
        var now = _asked.AddDays(3);
        var newStart = Day(host).Schedule.StartsAt.AddDays(daysLater);
        TrainingSessionPlanningDomainService.RescheduleOccurrence(host.Session, host.Calendar, Day(host).Id,
            OccurrenceSchedule.Create(newStart, newStart.AddHours(3)).ShouldBeSuccess(), RescheduleReason.Planned, UserId.Generate(), now)
            .ShouldBeSuccess();

        EnrollmentDomainService.MoveMakeUp(host.Session, makeUp, now).ShouldBeSuccess();

        makeUp.Status.At(makeUp.ConfirmBy, makeUp.ClosesAt, now).Should().Be(MakeUpStatus.Requested);
        makeUp.ConfirmBy.Should().Be(now);
        makeUp.ReopenedAt.Should().BeNull();
        Day(host).Occupancy.Should().Be(OccurrenceOccupancy.Empty);
    }

    /// <summary>A lost class sends the request back to the trainer, who designates another one.</summary>
    [Fact]
    public async Task LostClass_ReopensTheRequest()
    {
        var host = Host();
        var makeUp = await BookedAsync(host);

        EnrollmentDomainService.ReopenMakeUp(host.Session, makeUp, _asked).ShouldBeSuccess();

        makeUp.Status.Should().Be(MakeUpStatus.Requested);
        makeUp.ReopenedAt.Should().Be(_asked);
        makeUp.BookedAt.Should().BeNull();
        Step(makeUp).Should().Be(MakeUpStep.Reopened);
        (await ProposeAsync(Host(), makeUp)).ShouldBeSuccess();
        makeUp.ReopenedAt.Should().BeNull();
        makeUp.PlaceLostAt.Should().BeNull();
    }

    /// <summary>A closed make-up gives its place back before the class, and stays once the class started.</summary>
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task Close_ReleasesOnlyAPlaceNotUsedYet(bool started)
    {
        var host = Host();
        var makeUp = await BookedAsync(host);
        makeUp.ClearDomainEvents();
        var now = started ? Day(host).Schedule.StartsAt : _asked;

        EnrollmentDomainService.CloseMakeUp(host.Session, makeUp, now).ShouldBeSuccess();

        makeUp.Status.Should().Be(started ? MakeUpStatus.Booked : MakeUpStatus.Closed);
        Day(host).Occupancy.Total.Should().Be(started ? 1 : 0);
        makeUp.DomainEvents.Should().BeEmpty();
    }

    /// <summary>ENR-78, ATT-34. A place held is no appointment: whoever had not confirmed when the class starts is not on its sheet.</summary>
    [Fact]
    public async Task HostSheet_NamesOnlyTheGuestsWhoConfirmed()
    {
        var host = Host();
        var confirmed = await BookedAsync(host);
        var hesitant = Enroll(_session, UserId.Generate());
        hesitant.ChangeAbsence(_session, _missed.Id, hesitant.Participant, false, Moments.Now).ShouldBeSuccess();
        var sheet = AttendanceSheet.Open(_session, _missed.Id, [hesitant], _missed.Schedule.StartsAt).ShouldBeSuccess();
        sheet.RecordMark(hesitant.Id, AttendanceMark.Absent, UserId.Generate(), _missed.Schedule.StartsAt).ShouldBeSuccess();
        sheet.Close(_missed.Schedule.EndsAt).ShouldBeSuccess();
        var unanswered = (await EnrollmentDomainService.RequestMakeUpAsync(MakeUpId.Generate(), _session, hesitant, sheet, [], [], null,
            new EnrollmentQuestions(), _asked)).ShouldBeSuccess();
        (await EnrollmentDomainService.ProposeMakeUpAsync(host.Session, Day(host).Id, unanswered, hesitant, host.Session.TrainerId,
            new EnrollmentQuestions(), _asked)).ShouldBeSuccess();
        Day(host).Occupancy.OnsiteGuests.Should().Be(2);

        var opened = AttendanceSheet.Open(host.Session, Day(host).Id, [], Day(host).Schedule.StartsAt, [confirmed, unanswered]).ShouldBeSuccess();

        opened.Entries.Should().ContainSingle().Which.EnrollmentId.Should().Be(_enrollment.Id);
        unanswered.Status.Should().Be(MakeUpStatus.Proposed, "the settlement has not come yet");
    }

    /// <summary>
    /// The guest is marked on the host sheet, never evaluated there, and one attended make-up is all an
    /// absence gets, while a missed one leaves room for another request.
    /// </summary>
    [Theory]
    [InlineData("Present", true)]
    [InlineData("Late", true)]
    [InlineData("Absent", false)]
    [InlineData("NotRecorded", false)]
    public async Task HostSheet_TellsWhetherTheAbsenceIsMadeUp(string mark, bool madeUp)
    {
        var host = Host();
        var regular = Enroll(host.Session, UserId.Generate());
        var makeUp = await BookedAsync(host);
        var day = Day(host).Schedule;
        var sheet = AttendanceSheet.Open(host.Session, Day(host).Id, [regular], day.StartsAt, [makeUp]).ShouldBeSuccess();
        sheet.Entries.Select(entry => (entry.EnrollmentId, entry.IsGuest)).Should()
            .BeEquivalentTo([(regular.Id, false), (_enrollment.Id, true)]);
        var trainer = UserId.Generate();
        if (mark != "NotRecorded")
        {
            sheet.RecordMark(_enrollment.Id, AttendanceMark.Take(mark).ShouldBeSuccess(), trainer, day.StartsAt).ShouldBeSuccess();
        }

        (await RequestAsync(earlier: [makeUp], hostSheets: [sheet], now: day.EndsAt)).ShouldContainError(MakeUpErrorCodes.AlreadyOpen);
        sheet.Close(day.EndsAt).ShouldBeSuccess();
        sheet.Evaluate(Evaluations.Of(_enrollment.Id, 8, null, [], day.EndsAt), TrainingSessionStatus.Published)
            .ShouldContainError(AttendanceSheetErrorCodes.GuestNotEvaluated);

        var againResult = await RequestAsync(earlier: [makeUp], hostSheets: [sheet], now: day.EndsAt);

        _sheet.Entries.Single().Mark.Should().Be(AttendanceMark.Absent);
        if (madeUp)
        {
            againResult.ShouldContainError(MakeUpErrorCodes.AlreadyMadeUp);
            makeUp.Status.Should().Be(MakeUpStatus.Booked);
        }
        else
        {
            againResult.ShouldBeSuccess();
            makeUp.Status.Should().Be(MakeUpStatus.Missed);
        }
    }

    /// <summary>Correcting the absence is announced, and correcting a guest's mark concerns no absence.</summary>
    [Fact]
    public async Task CorrectedAbsence_IsAnnouncedForTheParticipantAlone()
    {
        var trainer = UserId.Generate();
        var host = Host();
        var makeUp = await BookedAsync(host);
        var day = Day(host).Schedule;
        var sheet = AttendanceSheet.Open(host.Session, Day(host).Id, [], day.StartsAt, [makeUp]).ShouldBeSuccess();
        sheet.RecordMark(_enrollment.Id, AttendanceMark.Absent, trainer, day.StartsAt).ShouldBeSuccess();
        sheet.RecordMark(_enrollment.Id, AttendanceMark.Present, trainer, day.EndsAt).ShouldBeSuccess();
        sheet.DomainEvents.Should().BeEmpty();

        _sheet.RecordMark(_enrollment.Id, AttendanceMark.Present, trainer, _missed.Schedule.EndsAt).ShouldBeSuccess();

        _sheet.DomainEvents.Should().ContainSingle().Which.Should().Be(
            new AbsenceCorrectedDomainEvent(_enrollment.Id, _missed.Id));
    }

    /// <summary>An enrollment that ended asks for nothing and gets no class.</summary>
    [Fact]
    public async Task EndedEnrollment_IsAnnounced_AndMakesNothingUp()
    {
        var host = Host();
        var makeUp = await ProposedAsync(host);
        _enrollment.ClearDomainEvents();
        EnrollmentDomainService.Exclude(_session, _enrollment, UserId.Generate(), _session.TrainerId, false,
            ExclusionMotive.Create("Theft", "Explained at the meeting").ShouldBeSuccess(), _asked).ShouldBeSuccess();

        _enrollment.DomainEvents.OfType<EnrollmentEndedDomainEvent>().Should().ContainSingle()
            .Which.Should().Be(new EnrollmentEndedDomainEvent(_enrollment.Id));
        (await RequestAsync()).ShouldContainError(EnrollmentErrorCodes.NotActive);
        (await ConfirmAsync(host, makeUp)).ShouldContainError(EnrollmentErrorCodes.NotActive);
        makeUp.Status.Should().Be(MakeUpStatus.Proposed);
    }

    /// <summary>
    /// A session that only hosts a guest changes its dates by a reschedule and cannot go back to a draft, from the
    /// proposal on (SES-16, SES-17, LIF-05).
    /// </summary>
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task HostSession_KeepsItsPromisesToAGuest(bool confirmed)
    {
        var host = Host();
        var makeUp = confirmed ? await BookedAsync(host) : await ProposedAsync(host);

        TrainingSessionPlanningDomainService.RemoveOccurrence(host.Session, host.Calendar, Day(host).Id, _asked)
            .ShouldContainError(TrainingSessionErrorCodes.ScheduleFrozen);
        TrainingSessionPlanningDomainService.ChangeDelivery(host.Session, host.Calendar, Deliveries.Remote(), _asked)
            .ShouldContainError(TrainingSessionErrorCodes.DeliveryFrozen);
        host.Session.Unpublish(_asked).ShouldContainError(TrainingSessionErrorCodes.HasParticipants);

        EnrollmentDomainService.CancelMakeUp(host.Session, makeUp, _asked).ShouldBeSuccess();
        host.Session.Unpublish(_asked).ShouldBeSuccess();
    }

    /// <summary>
    /// ENR-83. Before the class begins and with nobody ever enrolled, a class of the host session is
    /// rescheduled while its own trainer teaches it. One that awaits a colleague is not.
    /// </summary>
    [Fact]
    public async Task HostSession_ReschedulesTheClassesItsTrainerTeaches()
    {
        var host = Host();
        var other = TrainingOccurrenceId.Generate();
        TrainingSessionPlanningDomainService.PlanOccurrence(host.Session, host.Calendar, other,
            OccurrenceSchedule.Create(_asked.AddDays(6), _asked.AddDays(6).AddHours(3)).ShouldBeSuccess(), _asked).ShouldBeSuccess();
        await BookedAsync(host);
        TrainingSessionPlanningDomainService.ProposeReplacement(host.Session, TrainerCalendar.OpenFor(TrainerId.Generate()),
            UserId.Generate(), [other], _asked).ShouldBeSuccess();

        Moved(other, 14).ShouldBeRefusedWith(TrainingSessionErrorCodes.InvalidReplacement,
            "An occurrence given to a colleague, or that still needs a trainer, cannot be rescheduled.");
        Moved(Day(host).Id, 7).ShouldBeSuccess();

        host.Session.HasEverHadAnEnrollment.Should().BeFalse();
        host.Session.Occurrences.Single(day => day.Id == other).Reschedules.Should().BeEmpty();
        host.Session.Occurrences.Single(day => day.Id != other).Reschedules.Should().ContainSingle();

        Result Moved(TrainingOccurrenceId occurrence, int days) => TrainingSessionPlanningDomainService.RescheduleOccurrence(
            host.Session, host.Calendar, occurrence,
            OccurrenceSchedule.Create(_asked.AddDays(days), _asked.AddDays(days).AddHours(3)).ShouldBeSuccess(),
            RescheduleReason.Planned, UserId.Generate(), _asked);
    }

    /// <summary>SES-35, ENR-83. A colleague who declined another class of the host session frees nothing a guest holds.</summary>
    [Fact]
    public async Task HostSession_AfterADeclinedRequest_StillKeepsItsPromisesToAGuest()
    {
        var host = Host();
        var other = TrainingOccurrenceId.Generate();
        TrainingSessionPlanningDomainService.PlanOccurrence(host.Session, host.Calendar, other,
            OccurrenceSchedule.Create(_asked.AddDays(6), _asked.AddDays(6).AddHours(3)).ShouldBeSuccess(), _asked).ShouldBeSuccess();
        await BookedAsync(host);
        var colleague = TrainerCalendar.OpenFor(TrainerId.Generate());
        TrainingSessionPlanningDomainService.ProposeReplacement(host.Session, colleague, UserId.Generate(), [other], _asked)
            .ShouldBeSuccess();
        TrainingSessionPlanningDomainService.AnswerReplacement(host.Session, colleague, host.Session.Replacements.Single().Id,
            false, true, new Dictionary<TrainerId, TrainerCalendar> { [host.Calendar.Id] = host.Calendar }, _asked, UserId.Generate())
            .ShouldBeSuccess();

        host.Session.Unpublish(_asked).ShouldContainError(TrainingSessionErrorCodes.HasParticipants);
        TrainingSessionPlanningDomainService.RemoveOccurrence(host.Session, host.Calendar, other, _asked)
            .ShouldContainError(TrainingSessionErrorCodes.ScheduleFrozen);
        host.Session.Occurrences.Single(day => day.Id == other).NeedsReplacement.Should().BeTrue();
    }

    /// <summary>
    /// A class made up counts for neither survey: the guest is not enrolled in the session that hosted them, and
    /// their own session still has no class they attended (ENR-95).
    /// </summary>
    [Fact]
    public async Task AttendedMakeUp_InvitesToNoSurvey()
    {
        var host = Host();
        var regular = Enroll(host.Session, UserId.Generate());
        var makeUp = await BookedAsync(host);
        var day = Day(host).Schedule;
        var hostSheet = AttendanceSheet.Open(host.Session, Day(host).Id, [regular], day.StartsAt, [makeUp]).ShouldBeSuccess();
        foreach (var enrollment in new[] { regular, _enrollment })
        {
            hostSheet.RecordMark(enrollment.Id, AttendanceMark.Present, UserId.Generate(), day.StartsAt).ShouldBeSuccess();
        }

        hostSheet.Close(day.EndsAt).ShouldBeSuccess();

        FeedbackSurvey.Invites(regular, [hostSheet]).Should().BeTrue();
        FeedbackSurvey.Invites(_enrollment, [_sheet, hostSheet]).Should().BeFalse();
    }

    private static Enrollment Enroll(TrainingSession session, UserId participant)
        => EnrollmentDomainService.EnrollAsync(session, EnrollmentId.Generate(), participant, null, DeliveryChoice.Onsite,
            new ParticipantVerifications(), new EnrollmentQuestions(), Moments.Now).GetAwaiter().GetResult().ShouldBeSuccess();

    private PlannedSession Host(DateTimeOffset? start = null, DeliveryConfiguration? delivery = null, TrainingId? training = null)
    {
        var begins = start ?? _asked.AddDays(5);
        var host = Sessions.ReadyDraft(delivery ?? Deliveries.Hybrid(), training ?? _session.TrainingId,
            OccurrenceSchedule.Create(begins, begins.AddHours(3)).ShouldBeSuccess());
        host.Session.ChangeEnrollmentPeriod(EnrollmentPeriod.Create(Moments.Now.AddDays(-7), begins.AddHours(-1)).ShouldBeSuccess(), Moments.Now)
            .ShouldBeSuccess();
        host.Session.PublishOnOffer(host.Calendar, Moments.Now).ShouldBeSuccess();

        return host;
    }

    private void ReportAbsence() => _enrollment
        .ChangeAbsence(_session, _missed.Id, _enrollment.Participant, false, Moments.Now).ShouldBeSuccess();

    private void RetractAbsence() => _enrollment
        .ChangeAbsence(_session, _missed.Id, _enrollment.Participant, null, Moments.Now).ShouldBeSuccess();

    private static TrainingOccurrence Day(PlannedSession host) => host.Session.Occurrences.MinBy(day => day.Schedule.StartsAt)!;

    private static MakeUpStep Step(MakeUp makeUp) => makeUp.DomainEvents.OfType<MakeUpChangedDomainEvent>().Last().Step;

    private static MemberAppointment Appointment(DateTimeOffset start, DateTimeOffset end)
        => MemberAppointment.Create(OccurrenceSchedule.Create(start, end).ShouldBeSuccess(), Deliveries.Location("Another street")).ShouldBeSuccess();

    private Task<Result<MakeUp>> RequestAsync(
        AttendanceSheet? sheet = null,
        bool useDefaultSheet = true,
        IReadOnlyCollection<MakeUp>? earlier = null,
        IReadOnlyCollection<AttendanceSheet>? hostSheets = null,
        TrainingSession? wish = null,
        DateTimeOffset? now = null)
        => EnrollmentDomainService.RequestMakeUpAsync(MakeUpId.Generate(), _session, _enrollment, useDefaultSheet ? _sheet : sheet,
            earlier ?? [], hostSheets ?? [], wish is null ? null : (wish, wish.Occurrences.Single().Id), new EnrollmentQuestions(), now ?? _asked);

    private Task<Result> ProposeAsync(PlannedSession host, MakeUp makeUp, DateTimeOffset? now = null)
        => EnrollmentDomainService.ProposeMakeUpAsync(host.Session, Day(host).Id, makeUp, _enrollment, host.Session.TrainerId,
            new EnrollmentQuestions(), now ?? _asked);

    private async Task<MakeUp> ProposedAsync(PlannedSession host)
    {
        var makeUp = (await RequestAsync()).ShouldBeSuccess();
        (await ProposeAsync(host, makeUp)).ShouldBeSuccess();

        return makeUp;
    }

    private async Task<MakeUp> BookedAsync(PlannedSession host)
    {
        var makeUp = await ProposedAsync(host);
        (await ConfirmAsync(host, makeUp)).ShouldBeSuccess();

        return makeUp;
    }

    private Task<Result> ConfirmAsync(PlannedSession host, MakeUp makeUp, DeliveryChoice? seat = null, DateTimeOffset? now = null,
        IReadOnlyList<MemberAppointment>? appointments = null, TravelAcknowledgment? acknowledgment = null)
        => EnrollmentDomainService.ConfirmMakeUpAsync(host.Session, makeUp, _enrollment, [makeUp], [], Day(host).Schedule.StartsAt,
            seat ?? DeliveryChoice.Onsite, appointments ?? [], acknowledgment, new EnrollmentQuestions(), now ?? _asked);

    private static void ExpectOrRefuse(Result result, bool accepted, ErrorCode refusal)
    {
        if (accepted)
        {
            result.ShouldBeSuccess();
        }
        else
        {
            result.ShouldContainError(refusal);
        }
    }
}
