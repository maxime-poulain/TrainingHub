using TrainingHub.Shared.Scheduling.Domain.Aggregates.AttendanceSheetAggregate.DomainEvents;
using AwesomeAssertions;
using TrainingHub.Shared.Common.Errors;
using TrainingHub.Shared.Common.Results;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.AttendanceSheetAggregate;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.AttendanceSheetAggregate.ValueObjects;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.EnrollmentAggregate;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.TrainerCalendarAggregate;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.TrainingSessionAggregate;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.TrainingSessionAggregate.ValueObjects;
using TrainingHub.Shared.Scheduling.Domain.Tests.Helpers;
using Xunit;

namespace TrainingHub.Shared.Scheduling.Domain.Tests.Aggregates.AttendanceSheetAggregate;

/// <summary>
/// An <see cref="AttendanceSheet"/> records whether an occurrence was given, as attested by
/// the trainer or presumed after a week of silence (ADR 0145).
/// </summary>
public sealed class AttendanceSheetTests
{
    private static readonly AttendanceCorrectionReason Reason = AttendanceCorrectionReason.Create("Signed register").ShouldBeSuccess();
    private static readonly UserId Author = UserId.Generate();
    private static readonly DateTimeOffset FirstDayStart = Moments.Now.AddDays(30);
    private static readonly DateTimeOffset FirstDayEnd = FirstDayStart.AddHours(3);

    /// <summary>
    /// A sheet opened once the day has started lists the enrollments that hold a seat that day,
    /// each with the seat held that day and no mark yet.
    /// </summary>
    [Fact]
    public async Task Open_OnceTheDayStarted_ListsTheEnrollmentsHoldingASeatWithTheSeatOfThatDay()
    {
        var (session, _) = Sessions.PublishedOverTwoDays();
        var firstDay = session.Occurrences.OrderBy(occurrence => occurrence.Schedule.StartsAt).First();
        var inTheRoom = await EnrollAsync(session, DeliveryChoice.Onsite);
        var movedAway = await EnrollAsync(session, DeliveryChoice.Onsite);
        EnrollmentDomainService.ChangeSeat(session, movedAway, firstDay.Id, DeliveryChoice.Remote, Moments.Now).ShouldBeSuccess();
        var withdrawn = await EnrollAsync(session, DeliveryChoice.Onsite);
        EnrollmentDomainService.Withdraw(session, withdrawn, Moments.Now).ShouldBeSuccess();

        var sheet = AttendanceSheet.Open(session, firstDay.Id, [inTheRoom, movedAway, withdrawn], FirstDayStart).ShouldBeSuccess();

        sheet.TrainingSessionId.Should().Be(session.Id);
        sheet.TrainingOccurrenceId.Should().Be(firstDay.Id);
        sheet.TrainerId.Should().Be(session.TrainerId);
        sheet.Outcome.Should().BeNull();
        sheet.Entries.Should().BeEquivalentTo(
        [
            AttendanceEntry.Begin(inTheRoom.Id, DeliveryChoice.Onsite),
            AttendanceEntry.Begin(movedAway.Id, DeliveryChoice.Remote),
        ]);
    }

    /// <summary>
    /// Two occurrences on the same calendar date have independent sheets and outcomes.
    /// </summary>
    [Fact]
    public void TwoOccurrencesOnTheSameDate_CanBeAttestedSeparately()
    {
        var (session, calendar) = Sessions.ReadyDraft();
        var morning = session.OnlyOccurrenceId();
        var afternoon = TrainingOccurrenceId.Generate();
        var later = Moments.ScheduleIn(days: 30, hours: 4);
        TrainingSessionPlanningDomainService.PlanOccurrence(session, calendar, afternoon, later, Moments.Now).ShouldBeSuccess();
        session.PublishOnOffer(calendar, Moments.Now).ShouldBeSuccess();

        var first = AttendanceSheet.Open(session, morning, [], FirstDayStart).ShouldBeSuccess();
        first.Close(FirstDayEnd).ShouldBeSuccess();
        var second = AttendanceSheet.Open(session, afternoon, [], later.StartsAt).ShouldBeSuccess();
        second.DeclareNotGiven(NotGivenCause.VenueUnavailable, null, later.EndsAt).ShouldBeSuccess();

        first.Id.Should().NotBe(second.Id);
        first.TrainingOccurrenceId.Should().Be(morning);
        second.TrainingOccurrenceId.Should().Be(afternoon);
        first.Outcome.Should().Be(OccurrenceOutcome.Given(FirstDayEnd));
        second.Outcome.Should().Be(OccurrenceOutcome.NotGiven(NotGivenCause.VenueUnavailable, null, later.EndsAt));
    }

    /// <summary>
    /// No sheet is opened before the occurrence starts.
    /// </summary>
    [Fact]
    public void Open_BeforeTheDayStarted_IsRefused()
    {
        var (session, _) = Sessions.PublishedOverTwoDays();

        AttendanceSheet.Open(session, session.Occurrences.First().Id, [], FirstDayStart.AddMinutes(-1))
            .ShouldContainError(AttendanceSheetErrorCodes.NotStarted);
    }

    /// <summary>
    /// An occurrence the session does not hold has no sheet.
    /// </summary>
    [Fact]
    public void Open_ForAnOccurrenceTheSessionDoesNotHold_IsRefused()
    {
        var (session, _) = Sessions.PublishedOverTwoDays();

        AttendanceSheet.Open(session, TrainingOccurrenceId.Generate(), [], FirstDayStart)
            .ShouldContainError(AttendanceSheetErrorCodes.UnknownOccurrence);
    }

    /// <summary>
    /// A draft was never held, so no day of it has a sheet.
    /// </summary>
    [Fact]
    public void Open_ForADraft_IsRefused()
    {
        var (session, _) = Sessions.ReadyDraft();

        AttendanceSheet.Open(session, session.Occurrences.Single().Id, [], FirstDayStart)
            .ShouldContainError(AttendanceSheetErrorCodes.OccurrenceNotHeld);
    }

    /// <summary>
    /// A session canceled while its first day was running was not held that day, and so no sheet is
    /// opened for it; the days that ended before the cancellation were held.
    /// </summary>
    [Fact]
    public void Open_ForADayThatEndedAfterTheCancellation_IsRefusedWhileEarlierDaysAreHeld()
    {
        var (session, calendar) = Sessions.PublishedOverTwoDays();
        var days = session.Occurrences.OrderBy(occurrence => occurrence.Schedule.StartsAt).ToList();
        var canceledAt = days[0].Schedule.EndsAt.AddHours(1);
        TrainingSessionPlanningDomainService.Cancel(session, calendar, Cancellations.ByTheTrainer(canceledAt)).ShouldBeSuccess();

        AttendanceSheet.Open(session, days[0].Id, [], canceledAt).ShouldBeSuccess();
        AttendanceSheet.Open(session, days[1].Id, [], days[1].Schedule.StartsAt)
            .ShouldContainError(AttendanceSheetErrorCodes.OccurrenceNotHeld);
    }

    /// <summary>
    /// A move at the first start leaves withdrawal closed. Attendance follows the new schedule.
    /// </summary>
    [Fact]
    public async Task Reschedule_AfterTheStart_KeepsTheParticipantAndTheirSeat()
    {
        var (session, calendar) = Sessions.PublishedOverTwoDays(Deliveries.Hybrid());
        var first = session.Occurrences.MinBy(day => day.Schedule.StartsAt)!;
        var second = session.Occurrences.MaxBy(day => day.Schedule.StartsAt)!;
        var enrollment = await EnrollAsync(session, DeliveryChoice.Remote);
        enrollment.ClearDomainEvents();
        var sheet = AttendanceSheet.Open(session, first.Id, [enrollment], FirstDayStart).ShouldBeSuccess();
        var later = Moments.ScheduleIn(40);
        TrainingSessionPlanningDomainService.RescheduleOccurrence(session, calendar, first.Id,
            later, RescheduleReason.Unforeseen, Cancellations.Trainer, FirstDayStart).ShouldBeSuccess();
        sheet.Reschedule(later).ShouldBeSuccess();
        var now = FirstDayStart.AddMinutes(1);

        first.FirstStart.Should().Be(FirstDayStart);
        first.Schedule.Should().Be(later);
        sheet.RecordMark(enrollment.Id, AttendanceMark.Present, Author, now).ShouldContainError(AttendanceSheetErrorCodes.NotStarted);
        sheet.Entries.Single().Mark.Should().Be(AttendanceMark.NotRecorded);
        EnrollmentDomainService.Withdraw(session, enrollment, now).ShouldContainError(EnrollmentErrorCodes.SessionStarted);
        EnrollmentDomainService.WithdrawTheErasedAccount(session, enrollment, now).ShouldContainError(EnrollmentErrorCodes.SessionStarted);
        EnrollmentDomainService.ChangeSeat(session, enrollment, first.Id, DeliveryChoice.Onsite, now)
            .ShouldContainError(TrainingSessionErrorCodes.OccurrenceStarted);
        EnrollmentDomainService.ChangeSeat(session, enrollment, first.Id, DeliveryChoice.Remote, now).ShouldBeSuccess();

        enrollment.DomainEvents.Should().BeEmpty();
        session.Occupancy.Total.Should().Be(1);
        first.Occupancy.Onsite.Should().Be(0);
        sheet.Entries.Single().Seat.Should().Be(DeliveryChoice.Remote);
        EnrollmentDomainService.ChangeSeat(session, enrollment, second.Id, DeliveryChoice.Onsite, now)
            .ShouldContainError(TrainingSessionErrorCodes.SeatChangeTooLate);
        sheet.RecordMark(enrollment.Id, AttendanceMark.Present, Author, later.StartsAt).ShouldBeSuccess();
    }

    /// <summary>
    /// A move before the original start still lets the participant leave when that time passes.
    /// </summary>
    [Fact]
    public async Task Reschedule_BeforeTheStart_KeepsWithdrawalOpenUntilTheNewDate()
    {
        var (session, calendar) = Sessions.Published();
        var enrollment = await EnrollAsync(session, DeliveryChoice.Onsite);
        var later = Moments.ScheduleIn(40);
        TrainingSessionPlanningDomainService.RescheduleOccurrence(session, calendar, session.OnlyOccurrenceId(),
            later, RescheduleReason.Unforeseen, Cancellations.Trainer, FirstDayStart.AddTicks(-1)).ShouldBeSuccess();

        session.Occurrences.Single().FirstStart.Should().Be(later.StartsAt);
        AttendanceSheet.Open(session, session.OnlyOccurrenceId(), [enrollment], FirstDayStart)
            .ShouldContainError(AttendanceSheetErrorCodes.NotStarted);
        EnrollmentDomainService.Withdraw(session, enrollment, FirstDayStart).ShouldBeSuccess();
    }

    /// <summary>
    /// A cancellation in the first instant interrupts that day, even after its roster was canceled.
    /// </summary>
    [Fact]
    public async Task Cancel_AtTheStart_RecordsTheInterruptionWithTheCanceledEnrollment()
    {
        var (session, calendar) = Sessions.Published();
        var enrollment = await EnrollAsync(session, DeliveryChoice.Onsite);
        TrainingSessionPlanningDomainService.Cancel(session, calendar, Cancellations.ByTheTrainer(FirstDayStart)).ShouldBeSuccess();
        EnrollmentDomainService.CancelWithItsSession(session, enrollment).ShouldBeSuccess();

        var sheet = AttendanceSheet.Open(session, session.OnlyOccurrenceId(), [enrollment], FirstDayStart).ShouldBeSuccess();

        sheet.Outcome.Should().Be(OccurrenceOutcome.Interrupted(FirstDayStart));
        sheet.Entries.Single().EnrollmentId.Should().Be(enrollment.Id);
        AttendanceSheet.OpenToPresume(session, session.OnlyOccurrenceId(), [enrollment], FirstDayEnd.AddDays(7))
            .ShouldContainError(AttendanceSheetErrorCodes.AlreadyHasOutcome);
    }

    /// <summary>The exact end belongs to the days that may still be attested.</summary>
    [Fact]
    public void Cancel_AtTheEnd_LeavesTheFinishedDayToTheTrainer()
    {
        var (session, calendar) = Sessions.PublishedOverTwoDays();
        var day = session.Occurrences.MinBy(candidate => candidate.Schedule.StartsAt)!;
        TrainingSessionPlanningDomainService.Cancel(session, calendar, Cancellations.ByTheTrainer(FirstDayEnd)).ShouldBeSuccess();

        var sheet = AttendanceSheet.Open(session, day.Id, [], FirstDayEnd).ShouldBeSuccess();

        sheet.Interrupt(session).ShouldContainError(AttendanceSheetErrorCodes.NotInterrupted);
        sheet.Close(FirstDayEnd).ShouldBeSuccess();
        sheet.Outcome.Should().Be(OccurrenceOutcome.Given(FirstDayEnd));
    }

    /// <summary>Another move before the new date preserves the first start even on cancellation.</summary>
    [Fact]
    public async Task Cancel_BetweenTheInterruptedSittingAndItsReplacement_PreservesTheRoster()
    {
        var (session, calendar) = Sessions.Published();
        var day = session.OnlyOccurrenceId();
        var enrollment = await EnrollAsync(session, DeliveryChoice.Onsite);
        var canceledAt = FirstDayStart.AddDays(1);
        TrainingSessionPlanningDomainService.RescheduleOccurrence(session, calendar, day,
            Moments.ScheduleIn(40), RescheduleReason.Unforeseen, Cancellations.Trainer, FirstDayStart.AddHours(1)).ShouldBeSuccess();
        TrainingSessionPlanningDomainService.RescheduleOccurrence(session, calendar, day,
            Moments.ScheduleIn(42), RescheduleReason.Planned, Cancellations.Trainer, FirstDayStart.AddHours(2)).ShouldBeSuccess();
        TrainingSessionPlanningDomainService.Cancel(session, calendar, Cancellations.ByTheTrainer(canceledAt)).ShouldBeSuccess();
        EnrollmentDomainService.CancelWithItsSession(session, enrollment).ShouldBeSuccess();

        var sheet = AttendanceSheet.Open(session, day, [enrollment], canceledAt).ShouldBeSuccess();

        sheet.Outcome.Should().Be(OccurrenceOutcome.Interrupted(canceledAt));
        sheet.Entries.Single().EnrollmentId.Should().Be(enrollment.Id);
    }

    /// <summary>
    /// A mark is taken from the start of the day, and taking it again replaces the first one.
    /// </summary>
    [Fact]
    public async Task RecordMark_OnceTheDayStarted_ReplacesWhatWasRecorded()
    {
        var (sheet, enrollment) = await OpenAsync();

        sheet.RecordMark(enrollment.Id, AttendanceMark.Present, Author, FirstDayStart).ShouldBeSuccess();
        sheet.RecordMark(enrollment.Id, AttendanceMark.Late, Author, FirstDayStart.AddMinutes(20)).ShouldBeSuccess();

        sheet.Entries.Should().ContainSingle().Which.Mark.Should().Be(AttendanceMark.Late);
    }

    /// <summary>
    /// An enrollment that held no seat that day is not on the sheet.
    /// </summary>
    [Fact]
    public async Task RecordMark_ForAnEnrollmentNotOnTheSheet_IsRefused()
    {
        var (sheet, _) = await OpenAsync();

        sheet.RecordMark(EnrollmentId.Generate(), AttendanceMark.Absent, Author, FirstDayStart)
            .ShouldContainError(AttendanceSheetErrorCodes.UnknownParticipant);
    }

    /// <summary>
    /// The marks may be corrected after the outcome: a mistake is corrected through the marks and
    /// never through the outcome (ADR 0145).
    /// </summary>
    [Fact]
    public async Task RecordMark_AfterTheOutcome_StillCorrectsTheMarkAndLeavesTheOutcomeAlone()
    {
        var (sheet, enrollment) = await OpenAsync();
        sheet.RecordMark(enrollment.Id, AttendanceMark.Late, Author, FirstDayStart).ShouldBeSuccess();
        sheet.Close(FirstDayEnd).ShouldBeSuccess();
        var outcome = sheet.Outcome;

        sheet.RecordMark(enrollment.Id, AttendanceMark.Absent, Author, FirstDayEnd.AddHours(1)).ShouldBeSuccess();

        sheet.Entries.Single().Mark.Should().Be(AttendanceMark.Absent);
        sheet.Outcome.Should().Be(outcome);
    }

    /// <summary>
    /// Closing the sheet once the day has ended attests it, whatever the marks say.
    /// </summary>
    [Fact]
    public async Task Close_OnceTheDayEnded_AttestsTheDay()
    {
        var (sheet, _) = await OpenAsync();

        sheet.Close(FirstDayEnd).ShouldBeSuccess();

        sheet.Outcome.Should().Be(OccurrenceOutcome.Given(FirstDayEnd));
        sheet.Outcome.SaysTheOccurrenceWasGiven.Should().BeTrue();
    }

    /// <summary>
    /// A sheet is not closed while its day is running.
    /// </summary>
    [Fact]
    public async Task Close_BeforeTheDayEnded_IsRefused()
    {
        var (sheet, _) = await OpenAsync();

        sheet.Close(FirstDayEnd.AddMinutes(-1)).ShouldContainError(AttendanceSheetErrorCodes.NotOver);
        sheet.Outcome.Should().BeNull();
    }

    /// <summary>
    /// The outcome of a day never changes.
    /// </summary>
    [Fact]
    public async Task Close_ADayThatHasItsOutcome_IsRefused()
    {
        var (sheet, _) = await OpenAsync();
        sheet.Close(FirstDayEnd).ShouldBeSuccess();

        sheet.Close(FirstDayEnd.AddHours(1)).ShouldContainError(AttendanceSheetErrorCodes.AlreadyHasOutcome);
        sheet.DeclareNotGiven(NotGivenCause.Other, null, FirstDayEnd.AddHours(1))
            .ShouldContainError(AttendanceSheetErrorCodes.AlreadyHasOutcome);
        sheet.PresumeGiven(FirstDayEnd.AddDays(8)).ShouldContainError(AttendanceSheetErrorCodes.AlreadyHasOutcome);
    }

    /// <summary>
    /// A trainer who did not give the day says so, with a cause and a note that stays confidential.
    /// </summary>
    [Fact]
    public async Task DeclareNotGiven_OnceTheDayEnded_RecordsTheCauseAndTheNote()
    {
        var (sheet, _) = await OpenAsync();
        var note = CancellationNote.Create("The projector broke.").ShouldBeSuccess();

        sheet.DeclareNotGiven(NotGivenCause.VenueUnavailable, note, FirstDayEnd).ShouldBeSuccess();

        sheet.Outcome.Should().Be(OccurrenceOutcome.NotGiven(NotGivenCause.VenueUnavailable, note, FirstDayEnd));
        sheet.Outcome.SaysTheOccurrenceWasGiven.Should().BeFalse();
    }

    /// <summary>
    /// A day nobody attested is presumed given seven days after it ends, never sooner.
    /// </summary>
    [Fact]
    public async Task PresumeGiven_SevenDaysAfterTheDayEnded_RecordsAPresumedOutcomeAndLeavesTheMarks()
    {
        var (sheet, enrollment) = await OpenAsync();
        sheet.RecordMark(enrollment.Id, AttendanceMark.Present, Author, FirstDayStart).ShouldBeSuccess();

        sheet.PresumeGiven(FirstDayEnd.AddDays(7).AddMinutes(-1)).ShouldContainError(AttendanceSheetErrorCodes.NotYetPresumable);
        sheet.PresumeGiven(FirstDayEnd.AddDays(7)).ShouldBeSuccess();

        sheet.Outcome.Should().Be(OccurrenceOutcome.PresumedGiven(FirstDayEnd.AddDays(7)));
        sheet.Outcome.Kind.Should().Be(OccurrenceOutcome.PresumedGivenName, "a presumed day says it was presumed, never attested");
        sheet.Entries.Single().Mark.Should().Be(AttendanceMark.Present);
    }

    /// <summary>
    /// The sheet of a day nobody opened is built after the fact, once the delay has passed.
    /// </summary>
    [Fact]
    public async Task OpenToPresume_OnceTheDelayPassed_ListsWhoHeldASeatWithNothingRecorded()
    {
        var (session, _) = Sessions.PublishedOverTwoDays();
        var firstDay = session.Occurrences.OrderBy(occurrence => occurrence.Schedule.StartsAt).First();
        var enrollment = await EnrollAsync(session, DeliveryChoice.Remote);

        AttendanceSheet.OpenToPresume(session, firstDay.Id, [enrollment], FirstDayEnd.AddDays(7).AddMinutes(-1))
            .ShouldContainError(AttendanceSheetErrorCodes.NotYetPresumable);
        var sheet = AttendanceSheet.OpenToPresume(session, firstDay.Id, [enrollment], FirstDayEnd.AddDays(7)).ShouldBeSuccess();

        sheet.Outcome.Should().BeNull("the worker records the presumption through PresumeGiven");
        sheet.Entries.Should().ContainSingle().Which.Should().Be(AttendanceEntry.Begin(enrollment.Id, DeliveryChoice.Remote));
    }

    /// <summary>
    /// The marks a trainer can take are three; nothing takes a mark back to not recorded.
    /// </summary>
    [Theory]
    [InlineData("Present", true)]
    [InlineData("Late", true)]
    [InlineData("Absent", true)]
    [InlineData("NotRecorded", false)]
    [InlineData("Excused", false)]
    public void AttendanceMark_Take_AcceptsOnlyTheThreeMarksATrainerTakes(string name, bool accepted)
    {
        var result = AttendanceMark.Take(name);

        if (accepted)
        {
            result.ShouldBeSuccess().Name.Should().Be(name);
        }
        else
        {
            result.ShouldContainError(AttendanceSheetErrorCodes.UnknownMark);
        }
    }

    /// <summary>
    /// A cause the trainer sends is one of three.
    /// </summary>
    [Fact]
    public void NotGivenCause_Choose_RefusesWhatIsNotACause()
    {
        NotGivenCause.Choose("Other").ShouldBeSuccess().Should().Be(NotGivenCause.Other);
        NotGivenCause.Choose("BelowMinimum").ShouldContainError(AttendanceSheetErrorCodes.UnknownCause);
    }

    /// <summary>
    /// A day moved while it was under way takes its sheet along: the sheet is closed only once the
    /// day's new end has passed, and the marks already taken stay.
    /// </summary>
    [Fact]
    public async Task Reschedule_ADayUnderWay_MovesTheSheetWithIt_AndKeepsTheMarks()
    {
        var (sheet, enrollment) = await OpenAsync();
        sheet.RecordMark(enrollment.Id, AttendanceMark.Late, Author, FirstDayStart).ShouldBeSuccess();
        var later = OccurrenceSchedule.Create(FirstDayStart.AddDays(2), FirstDayEnd.AddDays(2)).ShouldBeSuccess();

        sheet.Reschedule(later).ShouldBeSuccess();

        sheet.Schedule.Should().Be(later);
        sheet.Entries.Single().Mark.Should().Be(AttendanceMark.Late);
        sheet.Close(FirstDayEnd).ShouldContainError(AttendanceSheetErrorCodes.NotOver);
        sheet.RecordMark(enrollment.Id, AttendanceMark.Present, Author, later.StartsAt.AddTicks(-1))
            .ShouldContainError(AttendanceSheetErrorCodes.NotStarted);
        sheet.RecordingClosesAt.Should().Be(later.EndsAt.AddDays(7));
        sheet.RecordMark(enrollment.Id, AttendanceMark.Present, Author, later.StartsAt).ShouldBeSuccess();
        sheet.Entries.Single().Corrections.Single().PreviousMark.Should().Be(AttendanceMark.Late);
        sheet.Close(later.EndsAt).ShouldBeSuccess();
    }

    /// <summary>
    /// A day that has its outcome is over, and its sheet does not move.
    /// </summary>
    [Fact]
    public async Task Reschedule_ADayWithItsOutcome_IsRefused()
    {
        var (sheet, _) = await OpenAsync();
        sheet.Close(FirstDayEnd).ShouldBeSuccess();
        var original = sheet.Schedule;

        sheet.Reschedule(OccurrenceSchedule.Create(FirstDayStart.AddDays(2), FirstDayEnd.AddDays(2)).ShouldBeSuccess())
            .ShouldContainError(AttendanceSheetErrorCodes.AlreadyHasOutcome);

        sheet.Schedule.Should().Be(original);
    }

    /// <summary>
    /// What a store holds is rebuilt through the factories, and parts that make no outcome a day can
    /// have, or a mark no sheet knows, are refused.
    /// </summary>
    [Fact]
    public void WhatAStoreHolds_IsRebuiltThroughFactories_ThatRefuseTheImpossible()
    {
        var recordedAt = FirstDayEnd;

        OccurrenceOutcome.Create(OccurrenceOutcome.GivenName, recordedAt, null, null).ShouldBeSuccess().SaysTheOccurrenceWasGiven.Should().BeTrue();
        OccurrenceOutcome.Create(OccurrenceOutcome.NotGivenName, recordedAt, NotGivenCause.Other, null).ShouldBeSuccess()
            .SaysTheOccurrenceWasGiven.Should().BeFalse();
        OccurrenceOutcome.Create(OccurrenceOutcome.NotGivenName, recordedAt, null, null).ShouldContainError(AttendanceSheetErrorCodes.InvalidOutcome);
        OccurrenceOutcome.Create(OccurrenceOutcome.GivenName, recordedAt, NotGivenCause.Other, null).ShouldContainError(AttendanceSheetErrorCodes.InvalidOutcome);
        OccurrenceOutcome.Create("Forgotten", recordedAt, null, null).ShouldContainError(AttendanceSheetErrorCodes.InvalidOutcome);

        var enrollmentId = EnrollmentId.Generate();
        AttendanceEntry.Create(enrollmentId, DeliveryChoice.Remote, AttendanceMark.NotRecorded).ShouldBeSuccess()
            .Mark.Should().Be(AttendanceMark.NotRecorded);
        AttendanceMark.Parse("Asleep").ShouldContainError(AttendanceSheetErrorCodes.UnknownMark);
    }

    /// <summary>A grade under three and a conduct concern are independent reasons for a negative entry.</summary>
    [Fact]
    public void Evaluation_SeparatesTheGradeFromConduct()
    {
        var enrollment = EnrollmentId.Generate();
        EvaluationScore.Create(-1).ShouldContainError(AttendanceSheetErrorCodes.InvalidScore);
        EvaluationScore.Create(11).ShouldContainError(AttendanceSheetErrorCodes.InvalidScore);
        Evaluations.Of(enrollment, 0, "Try again", [], FirstDayStart).IsNegative.Should().BeTrue();
        Evaluations.Of(enrollment, 2, "Review", [], FirstDayStart).IsNegative.Should().BeTrue();
        Evaluations.Of(enrollment, 3, "Review", [], FirstDayStart).IsNegative.Should().BeFalse();
        OccurrenceEvaluation.Create(enrollment, Evaluations.Score(10), null, ["Unknown"], FirstDayStart)
            .ShouldContainError(AttendanceSheetErrorCodes.InvalidMotive);
        OccurrenceEvaluation.Create(enrollment, Evaluations.Score(10), null, ["Other"], FirstDayStart)
            .ShouldContainError(AttendanceSheetErrorCodes.MissingComment);

        var evaluation = Evaluations.Of(enrollment, 10, "  Discuss privately  ",
            ["Other", "ArrivesLate", "Other"], FirstDayStart);
        evaluation.Comment.Should().Be("Discuss privately");
        evaluation.Motives.Should().Equal("ArrivesLate", "Other");
        evaluation.Score.IsNegative.Should().BeFalse();
        evaluation.IsNegative.Should().BeTrue();
    }

    /// <summary>Missing or absent marks never qualify. An invalid amendment leaves the original intact.</summary>
    [Fact]
    public async Task Evaluation_RequiresAttendanceAndAnExplanationBelowSix()
    {
        var (sheet, enrollment) = await OpenAsync();
        var id = enrollment.Id;
        var status = TrainingSessionStatus.Published;
        sheet.Evaluate(Evaluations.Of(id, 6, null, [], FirstDayStart), status)
            .ShouldContainError(AttendanceSheetErrorCodes.AttendanceRequired);
        sheet.RecordMark(id, AttendanceMark.Absent, Author, FirstDayStart).ShouldBeSuccess();
        sheet.Evaluate(Evaluations.Of(id, 6, null, [], FirstDayStart), status)
            .ShouldContainError(AttendanceSheetErrorCodes.AttendanceRequired);
        sheet.RecordMark(id, AttendanceMark.Late, Author, FirstDayStart).ShouldBeSuccess();
        sheet.Evaluate(Evaluations.Of(id, 6, null, [], FirstDayStart), status).ShouldBeSuccess();
        sheet.Evaluate(Evaluations.Of(id, 6, " ", [], FirstDayEnd), status).ShouldBeSuccess();
        OccurrenceEvaluation.Create(id, Evaluations.Score(5), "  ", [], FirstDayEnd).ShouldContainError(AttendanceSheetErrorCodes.MissingComment);
        sheet.Evaluate(Evaluations.Of(EnrollmentId.Generate(), 7, null, [], FirstDayEnd), status)
            .ShouldContainError(AttendanceSheetErrorCodes.AttendanceRequired);

        var original = sheet.Evaluations.Should().ContainSingle().Which;
        original.Score.Value.Should().Be(6);
        original.RecordedAt.Should().Be(FirstDayStart);
        sheet.DomainEvents.Should().ContainSingle().Which.Should().BeOfType<AbsenceCorrectedDomainEvent>();
        sheet.DeclareNotGiven(NotGivenCause.Other, null, FirstDayEnd).ShouldBeSuccess();
        sheet.Evaluate(Evaluations.Of(id, 8, null, [], FirstDayEnd), status)
            .ShouldContainError(AttendanceSheetErrorCodes.AttendanceRequired);
        sheet.Evaluations.Should().ContainSingle().Which.Should().Be(original);
    }

    /// <summary>The clock closes the window independently of session completion, even for an amendment.</summary>
    [Fact]
    public async Task Evaluation_ClosesExactlySevenDaysAfterTheEnd()
    {
        var (sheet, enrollment) = await OpenAsync();
        var id = enrollment.Id;
        var deadline = FirstDayEnd.AddDays(7);
        sheet.RecordMark(id, AttendanceMark.Present, Author, FirstDayStart).ShouldBeSuccess();
        sheet.Evaluate(Evaluations.Of(id, 8, null, [], FirstDayStart.AddTicks(-1)), TrainingSessionStatus.Published)
            .ShouldContainError(AttendanceSheetErrorCodes.EvaluationClosed);
        sheet.Evaluate(Evaluations.Of(id, 8, null, [], FirstDayStart), TrainingSessionStatus.Published)
            .ShouldBeSuccess();
        sheet.Close(FirstDayEnd).ShouldBeSuccess();
        sheet.Evaluate(Evaluations.Of(id, 9, null, [], FirstDayEnd), TrainingSessionStatus.Canceled)
            .ShouldContainError(AttendanceSheetErrorCodes.EvaluationClosed);
        sheet.Evaluate(Evaluations.Of(id, 9, null, [], deadline.AddTicks(-1)), TrainingSessionStatus.Completed)
            .ShouldBeSuccess();
        sheet.Evaluate(Evaluations.Of(id, 10, null, [], deadline), TrainingSessionStatus.Completed)
            .ShouldContainError(AttendanceSheetErrorCodes.EvaluationClosed);
        sheet.Evaluate(Evaluations.Of(id, 10, null, [], deadline.AddTicks(1)), TrainingSessionStatus.Published)
            .ShouldContainError(AttendanceSheetErrorCodes.EvaluationClosed);

        sheet.Evaluations.Select(item => item.Score.Value).Should().Equal(8, 9);
        sheet.Outcome!.Kind.Should().Be(OccurrenceOutcome.GivenName);
        sheet.DomainEvents.Should().BeEmpty();
    }

    /// <summary>A repeated mark is idempotent and only actual replacements enter the history.</summary>
    [Fact]
    public async Task RecordMark_TracksOnlyChangesBetweenRecordedMarks()
    {
        var (sheet, enrollment) = await OpenAsync();
        var id = enrollment.Id;
        sheet.RecordMark(id, AttendanceMark.Absent, Author, FirstDayStart).ShouldBeSuccess();
        sheet.RecordMark(id, AttendanceMark.Absent, Author, FirstDayStart.AddMinutes(1)).ShouldBeSuccess();
        sheet.Entries.Single().Corrections.Should().BeEmpty();
        var late = FirstDayStart.AddMinutes(10);
        sheet.RecordMark(id, AttendanceMark.Late, Author, late).ShouldBeSuccess();
        var firstRevision = sheet.Entries.Single();
        sheet.RecordMark(id, AttendanceMark.Present, Author, FirstDayEnd).ShouldBeSuccess();
        sheet.RecordMark(id, AttendanceMark.NotRecorded, Author, FirstDayEnd)
            .ShouldContainError(AttendanceSheetErrorCodes.UnknownMark);

        firstRevision.Corrections.Should().ContainSingle();
        var current = sheet.Entries.Single();
        current.Mark.Should().Be(AttendanceMark.Present);
        current.Corrections.Should().Equal(
            AttendanceCorrection.Create(AttendanceMark.Absent, AttendanceMark.Late, Author, late).ShouldBeSuccess(),
            AttendanceCorrection.Create(AttendanceMark.Late, AttendanceMark.Present, Author, FirstDayEnd).ShouldBeSuccess());
        current.Corrections[0].IsAdministrative.Should().BeFalse();
        sheet.DomainEvents.Should().ContainSingle().Which.Should().BeOfType<AbsenceCorrectedDomainEvent>();
    }

    /// <summary>First entry, correction and observation share both boundaries, even before settlement.</summary>
    [Fact]
    public async Task Recording_UsesExactBoundsForMarksAndObservations()
    {
        var (sheet, enrollment) = await OpenAsync();
        var id = enrollment.Id;
        var deadline = FirstDayEnd.AddDays(7);
        sheet.RecordMark(id, AttendanceMark.Absent, Author, deadline).ShouldContainError(AttendanceSheetErrorCodes.RecordingClosed);
        sheet.RecordMark(id, AttendanceMark.Present, Author, FirstDayStart.AddTicks(-1))
            .ShouldContainError(AttendanceSheetErrorCodes.NotStarted);
        sheet.RecordMark(id, AttendanceMark.Present, Author, FirstDayStart).ShouldBeSuccess();
        sheet.RecordObservation(id, Evaluations.Observation("Arrived", FirstDayStart)).ShouldBeSuccess();
        sheet.RecordMark(id, AttendanceMark.Late, Author, deadline.AddTicks(-1)).ShouldBeSuccess();
        sheet.RecordObservation(id, Evaluations.Observation("Delayed", deadline.AddTicks(-1))).ShouldBeSuccess();
        var line = sheet.Entries.Single();
        foreach (var instant in new[] { deadline, deadline.AddTicks(1) })
        {
            sheet.RecordMark(id, AttendanceMark.Absent, Author, instant).ShouldContainError(AttendanceSheetErrorCodes.RecordingClosed);
            sheet.RecordObservation(id, Evaluations.Observation("Absent", instant)).ShouldContainError(AttendanceSheetErrorCodes.RecordingClosed);
        }

        sheet.Entries.Single().Should().BeSameAs(line);
        sheet.DomainEvents.Should().BeEmpty();
    }

    /// <summary>The attendance outcome freezes a day that did not take place or was interrupted.</summary>
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task Recording_StopsWhenTheDayWasNotDelivered(bool interrupted)
    {
        var (session, calendar) = Sessions.PublishedOverTwoDays();
        var day = session.Occurrences.MinBy(candidate => candidate.Schedule.StartsAt)!;
        var enrollment = await EnrollAsync(session, DeliveryChoice.Remote);
        var sheet = AttendanceSheet.Open(session, day.Id, [enrollment], FirstDayStart).ShouldBeSuccess();
        sheet.RecordMark(enrollment.Id, AttendanceMark.Present, Author, FirstDayStart).ShouldBeSuccess();
        if (interrupted)
        {
            TrainingSessionPlanningDomainService.Cancel(session, calendar,
                Cancellations.ByTheTrainer(FirstDayStart.AddMinutes(1))).ShouldBeSuccess();
            sheet.Interrupt(session).ShouldBeSuccess();
        }
        else
        {
            sheet.DeclareNotGiven(NotGivenCause.Other, null, FirstDayEnd).ShouldBeSuccess();
        }

        var line = sheet.Entries.Single();
        sheet.RecordMark(enrollment.Id, AttendanceMark.Late, Author, FirstDayEnd)
            .ShouldContainError(AttendanceSheetErrorCodes.RecordingClosed);
        sheet.CorrectMarkByAdministrator(enrollment.Id, AttendanceMark.Present, AttendanceMark.Late, Reason, UserId.Generate(), FirstDayEnd)
            .ShouldContainError(AttendanceSheetErrorCodes.RecordingClosed);
        sheet.RecordObservation(enrollment.Id, Evaluations.Observation("Late", FirstDayEnd))
            .ShouldContainError(AttendanceSheetErrorCodes.RecordingClosed);
        sheet.Entries.Single().Should().BeSameAs(line);
    }

    /// <summary>Observers can describe an absence without a grade. Repeating the latest text adds nothing.</summary>
    [Fact]
    public async Task RecordObservation_RequiresAMarkAndKeepsPrivateHistory()
    {
        var (sheet, enrollment) = await OpenAsync();
        var id = enrollment.Id;
        sheet.RecordObservation(id, Evaluations.Observation("No show", FirstDayStart)).ShouldContainError(AttendanceSheetErrorCodes.MarkRequired);
        sheet.RecordMark(id, AttendanceMark.Absent, Author, FirstDayStart).ShouldBeSuccess();
        AttendanceObservation.Create("  ", FirstDayStart).ShouldContainError(AttendanceSheetErrorCodes.InvalidObservation);
        var limit = new string('x', AttendanceObservation.MaximumLength);
        AttendanceObservation.Create(limit + "x", FirstDayStart).ShouldContainError(AttendanceSheetErrorCodes.InvalidObservation);
        sheet.RecordObservation(id, Evaluations.Observation("  No show ", FirstDayStart)).ShouldBeSuccess();
        sheet.RecordObservation(id, Evaluations.Observation("No show", FirstDayEnd)).ShouldBeSuccess();
        sheet.RecordMark(id, AttendanceMark.Late, Author, FirstDayEnd).ShouldBeSuccess();
        sheet.RecordObservation(id, Evaluations.Observation(limit, FirstDayEnd)).ShouldBeSuccess();

        var entry = sheet.Entries.Single();
        entry.Observations.Should().Equal(AttendanceObservation.Create("No show", FirstDayStart).ShouldBeSuccess(),
            AttendanceObservation.Create(limit, FirstDayEnd).ShouldBeSuccess());
        entry.Corrections.Should().ContainSingle();
        sheet.Evaluations.Should().BeEmpty();
        sheet.DomainEvents.Should().ContainSingle().Which.Should().BeOfType<AbsenceCorrectedDomainEvent>();
    }

    /// <summary>A stored correction must join two recorded marks and the history must reach the current mark.</summary>
    [Fact]
    public void RebuildEntry_RejectsInconsistentHistories()
    {
        var id = EnrollmentId.Generate();
        var absent = AttendanceMark.Absent;
        var late = AttendanceMark.Late;
        AttendanceCorrection.Create(absent, absent, Author, FirstDayStart).ShouldContainError(AttendanceSheetErrorCodes.InvalidCorrection);
        AttendanceCorrection.Create(AttendanceMark.NotRecorded, late, Author, FirstDayStart)
            .ShouldContainError(AttendanceSheetErrorCodes.InvalidCorrection);
        AttendanceCorrection.Create(absent, AttendanceMark.NotRecorded, Author, FirstDayStart)
            .ShouldContainError(AttendanceSheetErrorCodes.InvalidCorrection);
        var correction = AttendanceCorrection.Create(absent, late, Author, FirstDayStart).ShouldBeSuccess();
        AttendanceEntry.Create(id, DeliveryChoice.Remote, absent, [correction])
            .ShouldContainError(AttendanceSheetErrorCodes.InvalidCorrection);
        AttendanceEntry.Create(id, DeliveryChoice.Remote, late, [correction, correction])
            .ShouldContainError(AttendanceSheetErrorCodes.InvalidCorrection);
        var note = AttendanceObservation.Create("No show", FirstDayStart).ShouldBeSuccess();
        AttendanceEntry.Create(id, DeliveryChoice.Remote, AttendanceMark.NotRecorded, [], [note])
            .ShouldContainError(AttendanceSheetErrorCodes.MarkRequired);
    }

    /// <summary>Missing, excessive or inconsistent private reasons cannot enter the history.</summary>
    [Fact]
    public void AdministrativeReason_IsRequiredAndTrimmed()
    {
        var limit = new string('x', AttendanceCorrectionReason.MaximumLength);
        AttendanceCorrectionReason.Create($" {limit} ").ShouldBeSuccess().Text.Should().Be(limit);
        AttendanceCorrectionReason.Create("  ").ShouldContainError(AttendanceSheetErrorCodes.InvalidCorrectionReason);
        AttendanceCorrectionReason.Create(limit + "x").ShouldContainError(AttendanceSheetErrorCodes.InvalidCorrectionReason);
        AttendanceCorrection.Restore(AttendanceMark.Late, AttendanceMark.Absent, Author, FirstDayEnd, isAdministrative: true, reason: null)
            .ShouldContainError(AttendanceSheetErrorCodes.InvalidCorrection);
        AttendanceCorrection.Restore(AttendanceMark.Late, AttendanceMark.Absent, Author, FirstDayEnd, isAdministrative: false, Reason)
            .ShouldContainError(AttendanceSheetErrorCodes.InvalidCorrection);
    }

    /// <summary>Only the mark is locked. The trainer may still explain an absence.</summary>
    [Fact]
    public async Task AdministrativeCorrection_ProtectsTheMarkAndPreservesObservations()
    {
        var (sheet, enrollment) = await OpenAsync();
        var id = enrollment.Id;
        var administrator = UserId.Generate();
        sheet.RecordMark(id, AttendanceMark.Present, Author, FirstDayStart).ShouldBeSuccess();
        sheet.CorrectMarkByAdministrator(id, AttendanceMark.Present, AttendanceMark.Absent, Reason, administrator, FirstDayStart)
            .ShouldBeSuccess();

        sheet.RecordMark(id, AttendanceMark.Late, Author, FirstDayEnd).ShouldContainError(AttendanceSheetErrorCodes.MarkLocked);
        sheet.RecordObservation(id, Evaluations.Observation("Called later", FirstDayEnd)).ShouldBeSuccess();
        sheet.CorrectMarkByAdministrator(id, AttendanceMark.Absent, AttendanceMark.Late, Reason, administrator, FirstDayEnd)
            .ShouldBeSuccess();

        var entry = sheet.Entries.Single();
        entry.IsMarkLocked.Should().BeTrue();
        entry.Mark.Should().Be(AttendanceMark.Late);
        entry.Observations.Should().ContainSingle().Which.Text.Should().Be("Called later");
        entry.Corrections.Select(change => change.NewMark).Should().Equal(AttendanceMark.Absent, AttendanceMark.Late);
        entry.Corrections[^1].Author.Should().Be(administrator);
        entry.Corrections[^1].IsAdministrative.Should().BeTrue();
        entry.Corrections[^1].Reason.Should().Be(Reason);
        sheet.DomainEvents.Should().ContainSingle().Which.Should().BeOfType<AbsenceCorrectedDomainEvent>();
    }

    /// <summary>Settlement and expiry of the trainer's window leave administrative corrections open.</summary>
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task AdministrativeCorrection_AfterTheDeadline_PreservesTheOutcome(bool presumed)
    {
        var (sheet, enrollment) = await OpenAsync();
        sheet.RecordMark(enrollment.Id, AttendanceMark.Absent, Author, FirstDayStart).ShouldBeSuccess();
        var settlementResult = presumed ? sheet.PresumeGiven(sheet.RecordingClosesAt) : sheet.Close(FirstDayEnd);
        settlementResult.ShouldBeSuccess();
        var outcome = sheet.Outcome;

        sheet.CorrectMarkByAdministrator(enrollment.Id, AttendanceMark.Absent, AttendanceMark.Present,
            Reason, UserId.Generate(), sheet.RecordingClosesAt.AddYears(1)).ShouldBeSuccess();

        sheet.Outcome.Should().BeSameAs(outcome);
        sheet.Entries.Single().Mark.Should().Be(AttendanceMark.Present);
    }

    /// <summary>An administrator cannot enter a first mark or overwrite a change made since reading it.</summary>
    [Fact]
    public async Task AdministrativeCorrection_RequiresADifferentCurrentRecordedMark()
    {
        var (sheet, enrollment) = await OpenAsync();
        var id = enrollment.Id;
        var administrator = UserId.Generate();
        var present = AttendanceMark.Present;
        var late = AttendanceMark.Late;
        sheet.CorrectMarkByAdministrator(id, present, late, Reason, administrator, FirstDayStart)
            .ShouldContainError(AttendanceSheetErrorCodes.InvalidCorrection);
        sheet.RecordMark(id, present, Author, FirstDayStart).ShouldBeSuccess();
        sheet.CorrectMarkByAdministrator(id, present, present, Reason, administrator, FirstDayStart)
            .ShouldContainError(AttendanceSheetErrorCodes.InvalidCorrection);
        sheet.CorrectMarkByAdministrator(id, late, AttendanceMark.Absent, Reason, administrator, FirstDayStart)
            .ShouldContainError(ErrorCodes.ConcurrencyConflict);
        sheet.CorrectMarkByAdministrator(EnrollmentId.Generate(), present, late, Reason, administrator, FirstDayStart)
            .ShouldContainError(ErrorCodes.NotFound);
        sheet.Reschedule(Moments.ScheduleIn(40)).ShouldBeSuccess();
        sheet.CorrectMarkByAdministrator(id, present, late, Reason, administrator, FirstDayEnd)
            .ShouldContainError(AttendanceSheetErrorCodes.NotStarted);

        sheet.Entries.Single().Corrections.Should().BeEmpty();
        sheet.Entries.Single().Mark.Should().Be(present);
    }

    /// <summary>Calendar limits use the UTC day and the last valid date of a shorter month.</summary>
    [Fact]
    public void Retention_UsesUtcAndTheActualInterruption()
    {
        var interruptedAt = new DateTimeOffset(2024, 3, 1, 0, 30, 0, TimeSpan.FromHours(1));
        var end = interruptedAt.AddDays(1);
        var outcome = OccurrenceOutcome.Interrupted(interruptedAt);
        var first = new DateTimeOffset(2025, 2, 28, 23, 30, 0, TimeSpan.Zero);
        var second = first.AddYears(1);

        ParticipantRetention.EvaluationExpired(end, outcome, first.AddTicks(-1)).Should().BeFalse();
        ParticipantRetention.EvaluationExpired(end, outcome, first).Should().BeTrue();
        ParticipantRetention.EvaluationExpired(end, OccurrenceOutcome.Given(end), first).Should().BeFalse();
        ParticipantRetention.AttendanceExpired(end, outcome, second.AddTicks(-1)).Should().BeFalse();
        ParticipantRetention.AttendanceExpired(end, outcome, second).Should().BeTrue();
        ParticipantRetention.EnrollmentExpired(interruptedAt, second.AddTicks(-1)).Should().BeFalse();
        ParticipantRetention.EnrollmentExpired(interruptedAt, second).Should().BeTrue();
    }

    /// <summary>Each pass removes only expired evidence and leaves the delivery outcome intact.</summary>
    [Fact]
    public async Task Retention_RemovesRevisionsAndNotesBeforeMarksAndCorrections()
    {
        var (sheet, enrollment) = await OpenAsync();
        var id = enrollment.Id;
        sheet.RecordMark(id, AttendanceMark.Late, Author, FirstDayStart).ShouldBeSuccess();
        sheet.RecordObservation(id, Evaluations.Observation("Private", FirstDayStart)).ShouldBeSuccess();
        sheet.Evaluate(Evaluations.Of(id, 1, "First", ["ArrivesLate"], FirstDayStart), TrainingSessionStatus.Published)
            .ShouldBeSuccess();
        sheet.Evaluate(Evaluations.Of(id, 6, null, [], FirstDayEnd), TrainingSessionStatus.Published)
            .ShouldBeSuccess();
        sheet.Close(FirstDayEnd).ShouldBeSuccess();
        var outcome = sheet.Outcome;
        var first = FirstDayEnd.AddMonths(12);
        var second = FirstDayEnd.AddMonths(24);

        sheet.RemoveExpiredData(first.AddTicks(-1)).ShouldBeSuccess();
        sheet.Evaluations.Should().HaveCount(2);
        sheet.Entries.Single().Observations.Should().ContainSingle();
        ParticipantRetention.NeedsCleanup(sheet, first).Should().BeTrue();
        sheet.RemoveExpiredData(first).ShouldBeSuccess();
        sheet.Evaluations.Should().BeEmpty();
        sheet.Entries.Single().Observations.Should().BeEmpty();
        ParticipantRetention.NeedsCleanup(sheet, first).Should().BeFalse();

        sheet.CorrectMarkByAdministrator(id, AttendanceMark.Late, AttendanceMark.Present, Reason, Author, second.AddTicks(-1))
            .ShouldBeSuccess();
        sheet.CorrectMarkByAdministrator(id, AttendanceMark.Present, AttendanceMark.Absent, Reason, Author, second)
            .ShouldContainError(AttendanceSheetErrorCodes.RecordingClosed);
        sheet.Entries.Single().Corrections.Should().ContainSingle();
        sheet.Entries.Single().Mark.Should().Be(AttendanceMark.Present);
        sheet.Evaluations.Should().BeEmpty();
        ParticipantRetention.NeedsCleanup(sheet, second).Should().BeTrue();
        sheet.RemoveExpiredData(second).ShouldBeSuccess();
        sheet.RemoveExpiredData(second.AddTicks(1)).ShouldBeSuccess();
        sheet.Entries.Should().BeEmpty();
        sheet.Outcome.Should().BeSameAs(outcome);
        ParticipantRetention.NeedsCleanup(sheet, second).Should().BeFalse();
        sheet.DomainEvents.Should().BeEmpty();
    }

    /// <summary>Removing private text leaves the fact, its reason category and its original time.</summary>
    [Fact]
    public async Task Retention_RemovesPrivateOutcomeText()
    {
        var (sheet, _) = await OpenAsync();
        var note = CancellationNote.Create("Private").ShouldBeSuccess();
        sheet.DeclareNotGiven(NotGivenCause.Other, note, FirstDayEnd.AddDays(1)).ShouldBeSuccess();

        sheet.RemoveExpiredData(FirstDayEnd.AddMonths(12)).ShouldBeSuccess();

        sheet.Outcome.Should().Be(OccurrenceOutcome.NotGiven(NotGivenCause.Other, null, FirstDayEnd.AddDays(1)));
    }

    /// <summary>A replacement cannot infer the mark on another trainer's sheet.</summary>
    [Fact]
    public async Task EarlierTeachingRemainsPrivateDuringCover()
    {
        var (session, initial) = Sessions.PublishedOverTwoDays();
        var enrollment = await EnrollAsync(session, DeliveryChoice.Onsite);
        var days = session.Occurrences.OrderBy(day => day.Schedule.StartsAt).ToArray();
        var now = days[0].Schedule.EndsAt;
        var replacement = TrainerCalendar.OpenFor(TrainerId.Generate());
        TrainingSessionPlanningDomainService.ProposeReplacement(session, replacement, Author, [days[1].Id], now)
            .ShouldBeSuccess();
        var calendars = new Dictionary<TrainerId, TrainerCalendar> { [initial.Id] = initial };
        TrainingSessionPlanningDomainService.AnswerReplacement(session, replacement, session.Replacements.Single().Id,
            true, true, calendars, now, UserId.Generate()).ShouldBeSuccess();

        var sheets = days.Select(day =>
        {
            var sheet = AttendanceSheet.Open(session, day.Id, [enrollment], day.Schedule.StartsAt).ShouldBeSuccess();
            sheet.RecordMark(enrollment.Id, AttendanceMark.Absent, Author, day.Schedule.StartsAt).ShouldBeSuccess();
            sheet.Close(day.Schedule.EndsAt).ShouldBeSuccess();
            return sheet;
        }).ToArray();
        sheets[1].SecondAbsences(sheets, days[1].Schedule.EndsAt).Should().BeEmpty();
    }

    /// <summary>Repeated reads and a third absence create no additional prompt or disciplinary event.</summary>
    [Fact]
    public async Task OnlyOneSheetOffersSupportWhileTheEvidenceIsRetained()
    {
        var (session, calendar) = Sessions.ReadyDraft(Deliveries.Hybrid());
        foreach (var day in new[] { 31, 32 })
        {
            TrainingSessionPlanningDomainService.PlanOccurrence(
                session, calendar, TrainingOccurrenceId.Generate(), Moments.ScheduleIn(days: day), Moments.Now)
                .ShouldBeSuccess();
        }

        session.PublishOnOffer(calendar, Moments.Now).ShouldBeSuccess();
        var enrollment = await EnrollAsync(session, DeliveryChoice.Onsite);
        var sheets = session.Occurrences.OrderBy(day => day.Schedule.StartsAt).Select(day =>
        {
            var sheet = AttendanceSheet.Open(session, day.Id, [enrollment], day.Schedule.StartsAt).ShouldBeSuccess();
            sheet.RecordMark(enrollment.Id, AttendanceMark.Absent, Author, day.Schedule.StartsAt).ShouldBeSuccess();
            sheet.Close(day.Schedule.EndsAt).ShouldBeSuccess();
            return sheet;
        }).ToArray();

        var now = sheets[2].Schedule.EndsAt;
        sheets[0].SecondAbsences(sheets, now).Should().BeEmpty();
        sheets[1].SecondAbsences(sheets, now).Should().Equal(enrollment.Id);
        sheets[1].SecondAbsences(sheets, now).Should().Equal(enrollment.Id);
        sheets[2].SecondAbsences(sheets, now).Should().BeEmpty();
        sheets[1].SecondAbsences(sheets, FirstDayEnd.AddMonths(24)).Should().BeEmpty();
        sheets.SelectMany(sheet => sheet.DomainEvents).Should().BeEmpty();
    }

    private static async Task<(AttendanceSheet Sheet, Enrollment Enrollment)> OpenAsync()
    {
        var (session, _) = Sessions.PublishedOverTwoDays();
        var firstDay = session.Occurrences.OrderBy(occurrence => occurrence.Schedule.StartsAt).First();
        var enrollment = await EnrollAsync(session, DeliveryChoice.Onsite);
        var sheet = AttendanceSheet.Open(session, firstDay.Id, [enrollment], FirstDayStart).ShouldBeSuccess();

        return (sheet, enrollment);
    }

    private static async Task<Enrollment> EnrollAsync(TrainingSession session, DeliveryChoice seat)
        => (await EnrollmentDomainService.EnrollAsync(
            session,
            EnrollmentId.Generate(),
            UserId.Create(Guid.NewGuid()),
            participantAsTrainer: null,
            seat,
            new ParticipantVerifications(),
            new EnrollmentQuestions(),
            Moments.Now)).ShouldBeSuccess();

    /// <summary>A pending request and a refusal preserve the evidence. Only a timely appeal may follow.</summary>
    [Fact]
    public async Task AttendanceReview_OneAppealAfterRefusalPreservesTheAuditTrail()
    {
        var (sheet, enrollment) = await OpenAsync();
        var id = enrollment.Id;
        var owner = enrollment.Participant;
        var administrator = UserId.Generate();
        var submitted = FirstDayEnd.AddDays(30).AddTicks(-1);
        var refused = submitted.AddDays(1);
        var appealed = refused.AddDays(7).AddTicks(-1);
        sheet.RecordMark(id, AttendanceMark.Absent, Author, FirstDayStart).ShouldBeSuccess();
        var original = sheet.Entries.Single();

        sheet.RequestAttendanceReview(enrollment, owner, AttendanceMark.Present, false, submitted).ShouldBeSuccess();
        sheet.RequestAttendanceReview(enrollment, owner, AttendanceMark.Present, false, submitted)
            .ShouldContainError(ErrorCodes.ConcurrencyConflict);
        sheet.Reviews.Should().ContainSingle().Which.Accepted.Should().BeNull();
        sheet.DecideAttendanceReview(id, ReviewedMark.Create("Absent", 0).ShouldBeSuccess(), submitted, false, false, null, administrator, refused)
            .ShouldBeSuccess();
        sheet.Entries.Single().Should().BeSameAs(original);
        sheet.RequestAttendanceReview(enrollment, owner, AttendanceMark.Present, false, refused)
            .ShouldContainError(ErrorCodes.ConcurrencyConflict);
        sheet.RequestAttendanceReview(enrollment, owner, AttendanceMark.Present, true, refused.AddDays(7))
            .ShouldContainError(AttendanceSheetErrorCodes.ReviewClosed);
        sheet.RequestAttendanceReview(enrollment, owner, AttendanceMark.Present, true, appealed).ShouldBeSuccess();
        sheet.DecideAttendanceReview(id, ReviewedMark.Create("Absent", 0).ShouldBeSuccess(), submitted, false, true, Reason, administrator, appealed)
            .ShouldContainError(ErrorCodes.ConcurrencyConflict);
        sheet.DecideAttendanceReview(id, ReviewedMark.Create("Absent", 0).ShouldBeSuccess(), appealed, true, true, null, administrator, appealed)
            .ShouldContainError(AttendanceSheetErrorCodes.InvalidCorrectionReason);
        sheet.Entries.Single().Should().BeSameAs(original);
        sheet.DecideAttendanceReview(id, ReviewedMark.Create("Absent", 0).ShouldBeSuccess(), appealed, true, true, Reason, administrator, appealed)
            .ShouldBeSuccess();
        sheet.Reviews.Select(review => review.Accepted).Should().Equal(false, true);
        sheet.Reviews[^1].ReviewedBy.Should().Be(administrator);
        var entry = sheet.Entries.Single();
        entry.Mark.Should().Be(AttendanceMark.Present);
        entry.IsMarkLocked.Should().BeTrue();
        entry.Corrections.Single().Reason.Should().Be(Reason);
        sheet.DomainEvents.Should().ContainSingle().Which.Should().BeOfType<AbsenceCorrectedDomainEvent>();
    }

    /// <summary>Refuse a foreign owner and enforce the exclusive deadline without changing the sheet.</summary>
    [Fact]
    public async Task AttendanceReview_OnlyTheOwnerWithinThirtyDays()
    {
        var (sheet, enrollment) = await OpenAsync();
        var owner = enrollment.Participant;
        var original = sheet.Entries.Single();
        sheet.RequestAttendanceReview(enrollment, UserId.Generate(), AttendanceMark.Present, false, FirstDayEnd)
            .ShouldContainError(ErrorCodes.NotFound);
        foreach (var now in new[] { FirstDayEnd.AddTicks(-1), FirstDayEnd.AddDays(30), FirstDayEnd.AddDays(30).AddTicks(1) })
        {
            sheet.RequestAttendanceReview(enrollment, owner, AttendanceMark.Present, false, now)
                .ShouldContainError(AttendanceSheetErrorCodes.ReviewClosed);
        }

        sheet.RequestAttendanceReview(enrollment, owner, AttendanceMark.NotRecorded, false, FirstDayEnd)
            .ShouldContainError(AttendanceSheetErrorCodes.InvalidReview);
        sheet.Entries.Single().Should().BeSameAs(original);
        sheet.Reviews.Should().BeEmpty();
        sheet.DomainEvents.Should().BeEmpty();
    }

    /// <summary>Escalation never lets the administration supply the first mark or overwrite a concurrent change.</summary>
    [Fact]
    public async Task AttendanceReview_MissingMarkRequiresTrainerAndFreshDecision()
    {
        var (sheet, enrollment) = await OpenAsync();
        var administrator = UserId.Generate();
        var id = enrollment.Id;
        sheet.RequestAttendanceReview(enrollment, enrollment.Participant, AttendanceMark.Late, false, FirstDayEnd)
            .ShouldBeSuccess();
        sheet.DecideAttendanceReview(id, ReviewedMark.Create("NotRecorded", 0).ShouldBeSuccess(), FirstDayEnd, false, true, Reason, administrator, FirstDayEnd)
            .ShouldContainError(AttendanceSheetErrorCodes.InvalidCorrection);
        sheet.Entries.Single().Mark.Should().Be(AttendanceMark.NotRecorded);
        sheet.RecordMark(id, AttendanceMark.Late, Author, FirstDayEnd).ShouldBeSuccess();
        sheet.DecideAttendanceReview(id, ReviewedMark.Create("NotRecorded", 0).ShouldBeSuccess(), FirstDayEnd, false, true, Reason, administrator, FirstDayEnd)
            .ShouldContainError(ErrorCodes.ConcurrencyConflict);
        sheet.Reviews.Single().Accepted.Should().BeNull();
        sheet.DecideAttendanceReview(id, ReviewedMark.Create("Late", 0).ShouldBeSuccess(), FirstDayEnd, false, true, null, administrator, FirstDayEnd)
            .ShouldBeSuccess();
        sheet.Entries.Single().Corrections.Should().BeEmpty();
        var expires = FirstDayEnd.AddMonths(24);
        sheet.DecideAttendanceReview(id, ReviewedMark.Create("Late", 0).ShouldBeSuccess(), FirstDayEnd, false, false, null, administrator, expires)
            .ShouldContainError(ErrorCodes.NotFound);
        sheet.RemoveExpiredData(expires).ShouldBeSuccess();
        sheet.Reviews.Should().BeEmpty();
        sheet.DomainEvents.Should().BeEmpty();
    }

    /// <summary>
    /// Once the trainer can no longer record, the answer to a pending request supplies the missing mark.
    /// It keeps its author, instant and reason, and only administration can change it afterwards.
    /// </summary>
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task AttendanceReview_MissingMarkAfterTheRecordingWindow_IsSuppliedByAdministration(bool presumed)
    {
        var (sheet, enrollment) = await OpenAsync();
        var id = enrollment.Id;
        var administrator = UserId.Generate();
        var missing = ReviewedMark.Create("NotRecorded", 0).ShouldBeSuccess();
        var closed = sheet.RecordingClosesAt;
        sheet.RequestAttendanceReview(enrollment, enrollment.Participant, AttendanceMark.Late, false, FirstDayEnd).ShouldBeSuccess();
        Result Decide(DateTimeOffset requestedAt, DateTimeOffset now, AttendanceCorrectionReason? reason)
            => sheet.DecideAttendanceReview(id, missing, requestedAt, false, true, reason, administrator, now);

        Decide(FirstDayEnd, closed.AddTicks(-1), Reason).ShouldContainError(AttendanceSheetErrorCodes.InvalidCorrection);
        if (presumed)
        {
            sheet.PresumeGiven(closed).ShouldBeSuccess();
        }

        var outcome = sheet.Outcome;
        Decide(FirstDayEnd.AddTicks(1), closed, Reason).ShouldContainError(ErrorCodes.ConcurrencyConflict);
        Decide(FirstDayEnd, closed, null).ShouldContainError(AttendanceSheetErrorCodes.InvalidCorrectionReason);
        sheet.CorrectMarkByAdministrator(id, AttendanceMark.Present, AttendanceMark.Late, Reason, administrator, closed)
            .ShouldContainError(AttendanceSheetErrorCodes.InvalidCorrection);
        sheet.Reviews.Single().Accepted.Should().BeNull();
        sheet.Entries.Single().Mark.Should().Be(AttendanceMark.NotRecorded);

        Decide(FirstDayEnd, closed, Reason).ShouldBeSuccess();

        sheet.Reviews.Single().Should().Match<AttendanceReview>(review =>
            review.Accepted == true && review.ReviewedBy == administrator && review.ReviewedAt == closed);
        var entry = sheet.Entries.Single();
        entry.Mark.Should().Be(AttendanceMark.Late);
        entry.IsMarkLocked.Should().BeTrue();
        entry.Corrections.Single().Should().Match<AttendanceCorrection>(change =>
            change.PreviousMark == AttendanceMark.NotRecorded && change.Author == administrator
            && change.CorrectedAt == closed && change.Reason == Reason);
        sheet.Outcome.Should().BeSameAs(outcome);
        sheet.DomainEvents.Should().BeEmpty();
        Decide(FirstDayEnd, closed, Reason).ShouldContainError(ErrorCodes.ConcurrencyConflict);
    }

    private static AttendanceInterval Visit(int? from, int? until)
        => AttendanceInterval.Create(from.HasValue ? FirstDayStart.AddMinutes(from.Value) : null,
            until.HasValue ? FirstDayStart.AddMinutes(until.Value) : null).ShouldBeSuccess();

    /// <summary>Missing observations are distinct from a visit entirely within a break.</summary>
    [Fact]
    public async Task AttendanceTime_CountsOnlyObservedMinutesOutsideBreaks()
    {
        var (sheet, _) = await OpenAsync();
        int? Minutes(AttendanceInterval[] visits, AttendanceInterval[]? breaks, DateTimeOffset? end)
            => AttendanceTime.Create(sheet.Schedule, visits, breaks, end, Author, FirstDayEnd).ShouldBeSuccess().Minutes;

        Minutes([Visit(20, 150)], [Visit(60, 75)], FirstDayEnd).Should().Be(115);
        Minutes([Visit(20, 65), Visit(70, 150)], [Visit(60, 75)], FirstDayEnd).Should().Be(115);
        Minutes([Visit(20, 60), Visit(90, 150)], [Visit(60, 75)], FirstDayEnd).Should().Be(100);
        Minutes([Visit(60, 75)], [Visit(60, 75)], FirstDayEnd).Should().Be(0);
        Minutes([Visit(0, 180)], [], FirstDayEnd).Should().Be(180);
        Minutes([Visit(null, 60)], [], FirstDayEnd).Should().BeNull();
        Minutes([Visit(20, null)], [], FirstDayEnd).Should().BeNull();
        Minutes([Visit(20, 60)], null, FirstDayEnd).Should().BeNull();
        Minutes([Visit(20, 60)], [], null).Should().BeNull();
    }

    /// <summary>Reject impossible observations rather than clipping or rounding them.</summary>
    [Fact]
    public async Task AttendanceTime_RefusesInvalidIntervals()
    {
        var (sheet, _) = await OpenAsync();
        foreach (var intervals in new AttendanceInterval[][]
                 {
                     [Visit(-1, 50)], [Visit(10, 181)], [Visit(0, 70), Visit(69, 90)],
                     [Visit(0, null), Visit(90, 100)], [Visit(0, 40), Visit(null, 90)]
                 })
        {
            AttendanceTime.Create(sheet.Schedule, intervals, [], FirstDayEnd, Author, FirstDayEnd)
                .ShouldContainError(AttendanceSheetErrorCodes.InvalidAttendanceTime);
            AttendanceTime.Create(sheet.Schedule, [], intervals, FirstDayEnd, Author, FirstDayEnd)
                .ShouldContainError(AttendanceSheetErrorCodes.InvalidAttendanceTime);
        }

        AttendanceInterval.Create(null, null).ShouldBeFailure();
        AttendanceInterval.Create(FirstDayEnd, FirstDayStart).ShouldBeFailure();
        AttendanceInterval.Create(FirstDayStart.AddTicks(1), FirstDayEnd).ShouldBeFailure();
        AttendanceTime.Create(sheet.Schedule, [Visit(0, 60)], [], FirstDayStart.AddMinutes(59), Author, FirstDayEnd)
            .ShouldBeFailure();
        AttendanceTime.Create(sheet.Schedule, [Visit(0, 60)], [], null, Author, FirstDayStart.AddMinutes(59))
            .ShouldBeFailure();
    }

    /// <summary>A reviewed correction is attributable, survives private note cleanup and expires with attendance.</summary>
    [Fact]
    public async Task RecordTime_CorrectionsRespectTheMarkAndRetention()
    {
        var (sheet, enrollment) = await OpenAsync();
        var id = enrollment.Id;
        var observed = AttendanceTime.Create(sheet.Schedule, [Visit(0, 150)], [], FirstDayEnd, Author, FirstDayEnd)
            .ShouldBeSuccess();
        sheet.RecordTime(id, observed, 0, FirstDayEnd).ShouldContainError(AttendanceSheetErrorCodes.AttendanceRequired);
        sheet.RecordMark(id, AttendanceMark.Present, Author, FirstDayStart).ShouldBeSuccess();
        sheet.RecordTime(id, observed, 0, FirstDayEnd).ShouldBeSuccess();
        sheet.RecordTime(id, observed, 1, FirstDayEnd).ShouldBeSuccess();
        sheet.RecordTime(id, observed, 0, FirstDayEnd).ShouldContainError(ErrorCodes.ConcurrencyConflict);
        sheet.Entries.Single().Times.Should().Equal(observed);
        sheet.RecordMark(id, AttendanceMark.Absent, Author, FirstDayEnd).ShouldBeSuccess();
        sheet.Entries.Single().AttendedMinutes(sheet.Schedule, null).Should().BeNull();
        sheet.RecordMark(id, AttendanceMark.Late, Author, FirstDayEnd).ShouldBeSuccess();
        sheet.Close(FirstDayEnd).ShouldBeSuccess();
        var admin = UserId.Generate();
        var correction = AttendanceTime.Create(sheet.Schedule, [Visit(20, 150)], [Visit(60, 75)],
            FirstDayEnd, admin, FirstDayEnd, Reason).ShouldBeSuccess();
        sheet.RecordTime(id, correction, 1, FirstDayEnd).ShouldBeSuccess();
        sheet.RecordTime(id, observed, 2, FirstDayEnd).ShouldContainError(AttendanceSheetErrorCodes.MarkLocked);
        sheet.RemoveExpiredData(FirstDayEnd.AddMonths(12)).ShouldBeSuccess();
        var entry = sheet.Entries.Single();
        entry.Times.Should().Equal(observed, correction);
        entry.Times[^1].Author.Should().Be(admin);
        entry.Times[^1].Reason.Should().Be(Reason);
        entry.AttendedMinutes(sheet.Schedule, sheet.Outcome).Should().Be(115);
        entry.AttendedMinutes(sheet.Schedule, OccurrenceOutcome.Interrupted(FirstDayEnd)).Should().BeNull();
        entry.AttendedMinutes(OccurrenceSchedule.Create(FirstDayEnd, FirstDayEnd.AddHours(1)).ShouldBeSuccess(), null)
            .Should().BeNull();
        sheet.RemoveExpiredData(FirstDayEnd.AddMonths(24)).ShouldBeSuccess();
        sheet.Entries.Should().BeEmpty();
    }

    /// <summary>Validate both independent inputs and distinguish successive reviews of the same mark.</summary>
    [Fact]
    public void ReviewedMark_ReportsBothErrorsAndIncludesTheRevisionInEquality()
    {
        var result = ReviewedMark.Create("Unknown", -1);
        result.ShouldContainError(AttendanceSheetErrorCodes.UnknownMark);
        result.ShouldContainError(AttendanceSheetErrorCodes.InvalidReview);
        ReviewedMark.Create("Absent", -1).ShouldContainError(AttendanceSheetErrorCodes.InvalidReview);

        var first = ReviewedMark.Create("Absent", 0).ShouldBeSuccess();
        first.Should().Be(ReviewedMark.Create("Absent", 0).ShouldBeSuccess());
        first.Should().NotBe(ReviewedMark.Create("Absent", 2).ShouldBeSuccess());
        first.Should().NotBe(ReviewedMark.Create("Late", 0).ShouldBeSuccess());
    }

    /// <summary>Two corrections cannot make an earlier decision current again.</summary>
    [Fact]
    public async Task AttendanceReview_ReturnToOriginalMarkRequiresFreshDecision()
    {
        var (sheet, enrollment) = await OpenAsync();
        var id = enrollment.Id;
        var submitted = FirstDayEnd;
        sheet.RecordMark(id, AttendanceMark.Absent, Author, FirstDayStart).ShouldBeSuccess();
        sheet.RequestAttendanceReview(enrollment, enrollment.Participant, AttendanceMark.Present, false, submitted).ShouldBeSuccess();
        sheet.RecordMark(id, AttendanceMark.Late, Author, submitted.AddMinutes(1)).ShouldBeSuccess();
        sheet.RecordMark(id, AttendanceMark.Absent, Author, submitted.AddMinutes(2)).ShouldBeSuccess();
        var administrator = UserId.Generate();
        var entry = sheet.Entries.Single();
        sheet.DecideAttendanceReview(id, ReviewedMark.Create("Absent", 0).ShouldBeSuccess(), submitted, false, true, Reason, administrator, submitted.AddMinutes(3))
            .ShouldContainError(ErrorCodes.ConcurrencyConflict);
        sheet.Entries.Single().Should().BeSameAs(entry);
        sheet.Reviews.Single().Accepted.Should().BeNull();
        sheet.DomainEvents.Should().ContainSingle().Which.Should().BeOfType<AbsenceCorrectedDomainEvent>();

        sheet.DecideAttendanceReview(id, ReviewedMark.Create("Absent", entry.Corrections.Count).ShouldBeSuccess(), submitted, false, true, Reason,
            administrator, submitted.AddMinutes(4)).ShouldBeSuccess();
        sheet.Entries.Single().Mark.Should().Be(AttendanceMark.Present);
        sheet.Reviews.Single().Accepted.Should().BeTrue();
    }
}
