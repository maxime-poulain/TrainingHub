using AwesomeAssertions;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.AttendanceSheetAggregate;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.AttendanceSheetAggregate.ValueObjects;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.EnrollmentAggregate;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.TrainingSessionAggregate;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.TrainingSessionAggregate.ValueObjects;
using TrainingHub.Shared.Scheduling.Domain.Tests.Helpers;
using Xunit;

namespace TrainingHub.Shared.Scheduling.Domain.Tests.Aggregates.AttendanceSheetAggregate;

/// <summary>
/// Behavior covered for <see cref="AttendanceSheet"/>: the proof that a day of a session was
/// given, by the sheet its trainer closes or by the presumption that follows a week of silence
/// (ADR 0145).
/// </summary>
/// <remarks>
/// Every session here lasts two days of three hours, thirty and thirty-one days after
/// <see cref="Moments.Now"/>, and everybody enrolls at <see cref="Moments.Now"/>.
/// </remarks>
public sealed class AttendanceSheetTests
{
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
    /// No sheet is opened before the day starts.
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
            .ShouldContainError(AttendanceSheetErrorCodes.DayNotHeld);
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
            .ShouldContainError(AttendanceSheetErrorCodes.DayNotHeld);
    }

    /// <summary>
    /// Moving a sitting that already began never reopens withdrawal or changes the roster of that sitting.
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
    }

    /// <summary>
    /// A move before the original start still lets the participant leave when that time passes.
    /// </summary>
    [Fact]
    public async Task Reschedule_BeforeTheStart_KeepsWithdrawalOpenUntilTheNewDate()
    {
        var (session, calendar) = Sessions.Published();
        var enrollment = await EnrollAsync(session, DeliveryChoice.Onsite);
        TrainingSessionPlanningDomainService.RescheduleOccurrence(session, calendar, session.OnlyOccurrenceId(),
            Moments.ScheduleIn(40), RescheduleReason.Unforeseen, Cancellations.Trainer, FirstDayStart.AddTicks(-1)).ShouldBeSuccess();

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

        sheet.Outcome.Should().Be(DayOutcome.Interrupted(FirstDayStart));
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
        sheet.Outcome.Should().Be(DayOutcome.Given(FirstDayEnd));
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
            Moments.ScheduleIn(41), RescheduleReason.Planned, Cancellations.Trainer, FirstDayStart.AddHours(2)).ShouldBeSuccess();
        TrainingSessionPlanningDomainService.Cancel(session, calendar, Cancellations.ByTheTrainer(canceledAt)).ShouldBeSuccess();
        EnrollmentDomainService.CancelWithItsSession(session, enrollment).ShouldBeSuccess();

        var sheet = AttendanceSheet.Open(session, day, [enrollment], canceledAt).ShouldBeSuccess();

        sheet.Outcome.Should().Be(DayOutcome.Interrupted(canceledAt));
        sheet.Entries.Single().EnrollmentId.Should().Be(enrollment.Id);
    }

    /// <summary>
    /// A mark is taken from the start of the day, and taking it again replaces the first one.
    /// </summary>
    [Fact]
    public async Task RecordMark_OnceTheDayStarted_ReplacesWhatWasRecorded()
    {
        var (sheet, enrollment) = await OpenAsync();

        sheet.RecordMark(enrollment.Id, AttendanceMark.Present, FirstDayStart).ShouldBeSuccess();
        sheet.RecordMark(enrollment.Id, AttendanceMark.Late, FirstDayStart.AddMinutes(20)).ShouldBeSuccess();

        sheet.Entries.Should().ContainSingle().Which.Mark.Should().Be(AttendanceMark.Late);
    }

    /// <summary>
    /// An enrollment that held no seat that day is not on the sheet.
    /// </summary>
    [Fact]
    public async Task RecordMark_ForAnEnrollmentNotOnTheSheet_IsRefused()
    {
        var (sheet, _) = await OpenAsync();

        sheet.RecordMark(EnrollmentId.Generate(), AttendanceMark.Absent, FirstDayStart)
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
        sheet.Close(FirstDayEnd).ShouldBeSuccess();
        var outcome = sheet.Outcome;

        sheet.RecordMark(enrollment.Id, AttendanceMark.Absent, FirstDayEnd.AddHours(1)).ShouldBeSuccess();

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

        sheet.Outcome.Should().Be(DayOutcome.Given(FirstDayEnd));
        sheet.Outcome.SaysTheDayWasGiven.Should().BeTrue();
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

        sheet.Outcome.Should().Be(DayOutcome.NotGiven(NotGivenCause.VenueUnavailable, note, FirstDayEnd));
        sheet.Outcome.SaysTheDayWasGiven.Should().BeFalse();
    }

    /// <summary>
    /// A day nobody attested is presumed given seven days after it ends, never sooner.
    /// </summary>
    [Fact]
    public async Task PresumeGiven_SevenDaysAfterTheDayEnded_RecordsAPresumedOutcomeAndLeavesTheMarks()
    {
        var (sheet, enrollment) = await OpenAsync();
        sheet.RecordMark(enrollment.Id, AttendanceMark.Present, FirstDayStart).ShouldBeSuccess();

        sheet.PresumeGiven(FirstDayEnd.AddDays(7).AddMinutes(-1)).ShouldContainError(AttendanceSheetErrorCodes.NotYetPresumable);
        sheet.PresumeGiven(FirstDayEnd.AddDays(7)).ShouldBeSuccess();

        sheet.Outcome.Should().Be(DayOutcome.PresumedGiven(FirstDayEnd.AddDays(7)));
        sheet.Outcome.Kind.Should().Be(DayOutcome.PresumedGivenName, "a presumed day says it was presumed, never attested");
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
        sheet.RecordMark(enrollment.Id, AttendanceMark.Late, FirstDayStart).ShouldBeSuccess();
        var later = OccurrenceSchedule.Create(FirstDayStart.AddDays(2), FirstDayEnd.AddDays(2)).ShouldBeSuccess();

        sheet.Reschedule(later).ShouldBeSuccess();

        sheet.Schedule.Should().Be(later);
        sheet.Entries.Single().Mark.Should().Be(AttendanceMark.Late);
        sheet.Close(FirstDayEnd).ShouldContainError(AttendanceSheetErrorCodes.NotOver);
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

        DayOutcome.Create(DayOutcome.GivenName, recordedAt, null, null).ShouldBeSuccess().SaysTheDayWasGiven.Should().BeTrue();
        DayOutcome.Create(DayOutcome.NotGivenName, recordedAt, NotGivenCause.Other, null).ShouldBeSuccess()
            .SaysTheDayWasGiven.Should().BeFalse();
        DayOutcome.Create(DayOutcome.NotGivenName, recordedAt, null, null).ShouldContainError(AttendanceSheetErrorCodes.InvalidOutcome);
        DayOutcome.Create(DayOutcome.GivenName, recordedAt, NotGivenCause.Other, null).ShouldContainError(AttendanceSheetErrorCodes.InvalidOutcome);
        DayOutcome.Create("Forgotten", recordedAt, null, null).ShouldContainError(AttendanceSheetErrorCodes.InvalidOutcome);

        var enrollmentId = EnrollmentId.Generate();
        AttendanceEntry.Create(enrollmentId, DeliveryChoice.Remote, AttendanceMark.NotRecorded.Name).ShouldBeSuccess()
            .Mark.Should().Be(AttendanceMark.NotRecorded);
        AttendanceEntry.Create(enrollmentId, DeliveryChoice.Remote, "Asleep").ShouldContainError(AttendanceSheetErrorCodes.UnknownMark);
    }

    /// <summary>A grade under three and a conduct concern are independent reasons for a negative entry.</summary>
    [Fact]
    public void Evaluation_SeparatesTheGradeFromConduct()
    {
        var enrollment = EnrollmentId.Generate();
        EvaluationScore.Create(-1).ShouldContainError(AttendanceSheetErrorCodes.InvalidScore);
        EvaluationScore.Create(11).ShouldContainError(AttendanceSheetErrorCodes.InvalidScore);
        OccurrenceEvaluation.Create(enrollment, 0, "Try again", [], FirstDayStart).ShouldBeSuccess().IsNegative.Should().BeTrue();
        OccurrenceEvaluation.Create(enrollment, 2, "Review", [], FirstDayStart).ShouldBeSuccess().IsNegative.Should().BeTrue();
        OccurrenceEvaluation.Create(enrollment, 3, "Review", [], FirstDayStart).ShouldBeSuccess().IsNegative.Should().BeFalse();
        OccurrenceEvaluation.Create(enrollment, 10, null, ["Unknown"], FirstDayStart)
            .ShouldContainError(AttendanceSheetErrorCodes.InvalidMotive);
        OccurrenceEvaluation.Create(enrollment, 10, null, ["Other"], FirstDayStart)
            .ShouldContainError(AttendanceSheetErrorCodes.MissingComment);

        var evaluation = OccurrenceEvaluation.Create(enrollment, 10, "  Discuss privately  ",
            ["Other", "ArrivesLate", "Other"], FirstDayStart).ShouldBeSuccess();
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
        sheet.Evaluate(id, 6, null, [], status, FirstDayStart).ShouldContainError(AttendanceSheetErrorCodes.AttendanceRequired);
        sheet.RecordMark(id, AttendanceMark.Absent, FirstDayStart).ShouldBeSuccess();
        sheet.Evaluate(id, 6, null, [], status, FirstDayStart).ShouldContainError(AttendanceSheetErrorCodes.AttendanceRequired);
        sheet.RecordMark(id, AttendanceMark.Late, FirstDayStart).ShouldBeSuccess();
        sheet.Evaluate(id, 6, null, [], status, FirstDayStart).ShouldBeSuccess();
        sheet.Evaluate(id, 6, " ", [], status, FirstDayEnd).ShouldBeSuccess();
        sheet.Evaluate(id, 5, "  ", [], status, FirstDayEnd).ShouldContainError(AttendanceSheetErrorCodes.MissingComment);
        sheet.Evaluate(EnrollmentId.Generate(), 7, null, [], status, FirstDayEnd)
            .ShouldContainError(AttendanceSheetErrorCodes.AttendanceRequired);

        var original = sheet.Evaluations.Should().ContainSingle().Which;
        original.Score.Value.Should().Be(6);
        original.RecordedAt.Should().Be(FirstDayStart);
        sheet.DomainEvents.Should().BeEmpty();
        sheet.DeclareNotGiven(NotGivenCause.Other, null, FirstDayEnd).ShouldBeSuccess();
        sheet.Evaluate(id, 8, null, [], status, FirstDayEnd).ShouldContainError(AttendanceSheetErrorCodes.AttendanceRequired);
        sheet.Evaluations.Should().ContainSingle().Which.Should().Be(original);
    }

    /// <summary>The clock closes the window independently of session completion, even for an amendment.</summary>
    [Fact]
    public async Task Evaluation_ClosesExactlySevenDaysAfterTheEnd()
    {
        var (sheet, enrollment) = await OpenAsync();
        var id = enrollment.Id;
        var deadline = FirstDayEnd.AddDays(7);
        sheet.RecordMark(id, AttendanceMark.Present, FirstDayStart).ShouldBeSuccess();
        sheet.Evaluate(id, 8, null, [], TrainingSessionStatus.Published, FirstDayStart.AddTicks(-1))
            .ShouldContainError(AttendanceSheetErrorCodes.EvaluationClosed);
        sheet.Evaluate(id, 8, null, [], TrainingSessionStatus.Published, FirstDayStart).ShouldBeSuccess();
        sheet.Close(FirstDayEnd).ShouldBeSuccess();
        sheet.Evaluate(id, 9, null, [], TrainingSessionStatus.Canceled, FirstDayEnd)
            .ShouldContainError(AttendanceSheetErrorCodes.EvaluationClosed);
        sheet.Evaluate(id, 9, null, [], TrainingSessionStatus.Completed, deadline.AddTicks(-1)).ShouldBeSuccess();
        sheet.Evaluate(id, 10, null, [], TrainingSessionStatus.Completed, deadline)
            .ShouldContainError(AttendanceSheetErrorCodes.EvaluationClosed);
        sheet.Evaluate(id, 10, null, [], TrainingSessionStatus.Published, deadline.AddTicks(1))
            .ShouldContainError(AttendanceSheetErrorCodes.EvaluationClosed);

        sheet.Evaluations.Select(item => item.Score.Value).Should().Equal(8, 9);
        sheet.Outcome!.Kind.Should().Be(DayOutcome.GivenName);
        sheet.DomainEvents.Should().BeEmpty();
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
}
