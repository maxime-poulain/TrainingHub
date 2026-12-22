using AwesomeAssertions;
using TrainingHub.Architecture.Tests.Framework;
using TrainingHub.Shared;
using TrainingHub.Shared.Scheduling.Application.EventHandlers;
using TrainingHub.Shared.Scheduling.Application.Settlements;
using TrainingHub.Shared.Scheduling.Domain;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.AttendanceSheetAggregate;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.AttendanceSheetAggregate.ValueObjects;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.EnrollmentAggregate;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.TrainingSessionAggregate;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.TrainingSessionAggregate.ValueObjects;
using TrainingHub.Shared.Scheduling.Domain.Tests.Helpers;
using Xunit;

namespace TrainingHub.Architecture.Tests.Rules;

/// <summary>
/// Who may prove a day, who may open its sheet and what moves it (ADR 0145, ADR 0149, ADR 0150).
/// </summary>
/// <remarks>
/// A day is proven by the sheet its trainer closes, or presumed by a worker once nobody has said
/// anything for seven days, and a session is completed by the same worker once every day has an
/// outcome. Each of those behaviors is public, because the application layer has to reach it, so
/// nothing in the compiler keeps a use case from calling one: a use case that completed a session,
/// or presumed a day, would compile and would make a person the author of what ADR 0145 gives to
/// nobody. Read off the compiled bodies, because the question is a call and not a dependency.
/// </remarks>
public sealed class AttendanceRules
{
    /// <summary>
    /// Grades and private notes expire at 12 months, marks and their corrections at 24, each counted
    /// in UTC from the occurrence end or from its interruption.
    /// </summary>
    /// <remarks>
    /// The two clocks are kept apart on purpose: an administrator may still have to correct a mark
    /// after the grade it carried has gone, and a correction must never lengthen either period. Each
    /// boundary is checked a tick before and at the anniversary, because a deadline that slips by
    /// one comparison reads exactly like one that holds. One end is written in Brussels time on the
    /// first of a month, which is the last day of the previous month in UTC: adding months in the
    /// end's own offset would expire it a day late in a leap year.
    /// </remarks>
    [Fact]
    [ArchitectureRule("0170",
        "Measure calendar months in UTC from the occurrence end or interruption. Exclude grades and private notes at 12 months.")]
    [ArchitectureRule("0170", "Close attendance reads and corrections at 24 months.")]
    public void RetentionSeparatesGradesFromCorrections()
    {
        var (session, _) = Sessions.Published();
        var schedule = session.Occurrences.Single().Schedule;
        var end = schedule.EndsAt.ToUniversalTime();
        var presumed = OccurrenceOutcome.PresumedGiven(end.AddDays(7));
        var interruptedAt = schedule.StartsAt.AddHours(1).ToUniversalTime();
        var interrupted = OccurrenceOutcome.Interrupted(interruptedAt);
        var brussels = new DateTimeOffset(2027, 3, 1, 0, 30, 0, TimeSpan.FromHours(1));
        var inUtc = brussels.ToUniversalTime().AddMonths(ParticipantRetention.EvaluationMonths);

        new (string Boundary, bool Holds)[]
            {
                ("a grade stays readable until 12 months after the end",
                    !ParticipantRetention.EvaluationExpired(end, presumed, end.AddMonths(12).AddTicks(-1))),
                ("a grade expires 12 months after the end",
                    ParticipantRetention.EvaluationExpired(end, presumed, end.AddMonths(12))),
                ("an interrupted occurrence's grade expires 12 months after the interruption, not after the scheduled end",
                    ParticipantRetention.EvaluationExpired(end, interrupted, interruptedAt.AddMonths(12))
                    && !ParticipantRetention.EvaluationExpired(end, interrupted, interruptedAt.AddMonths(12).AddTicks(-1))),
                ("the 12 months are counted in UTC, whatever offset the end was written in",
                    ParticipantRetention.EvaluationExpired(brussels, null, inUtc)
                    && !ParticipantRetention.EvaluationExpired(brussels, null, inUtc.AddTicks(-1))),
                ("marks and corrections stay readable until 24 months after the end",
                    !ParticipantRetention.AttendanceExpired(end, presumed, end.AddMonths(24).AddTicks(-1))),
                ("marks and corrections expire 24 months after the end",
                    ParticipantRetention.AttendanceExpired(end, presumed, end.AddMonths(24))),
                ("an administrator may correct a mark until 24 months after the end, after its grade expired",
                    AttendanceMark.CanCorrectAsAdministrator(schedule, presumed, end.AddMonths(24).AddTicks(-1))),
                ("an administrator may no longer correct a mark 24 months after the end",
                    !AttendanceMark.CanCorrectAsAdministrator(schedule, presumed, end.AddMonths(24))),
            }
            .Selected("retention boundary")
            .Where(boundary => !boundary.Holds)
            .Select(boundary =>
                $"{nameof(ParticipantRetention)} or {nameof(AttendanceMark)} no longer says that {boundary.Boundary}. " +
                "Grades and private notes expire at 12 months and marks at 24, from the end or the interruption in UTC, " +
                "and a correction lengthens neither (ADR 0170)")
            .ShouldHold();
    }

    /// <summary>
    /// An interruption stays on the day even if its trainer had yet to open the sheet.
    /// </summary>
    [Fact]
    [ArchitectureRule("0162", "a day cut short by cancellation can never be presumed given")]
    public void ADayCutShortByCancellation_IsNeverPresumedGiven()
    {
        var (session, calendar) = Sessions.Published();
        var day = session.Occurrences.Single();
        var during = day.Schedule.StartsAt.AddMinutes(15);
        TrainingSessionPlanningDomainService.Cancel(session, calendar, Cancellations.ByTheTrainer(during)).ShouldBeSuccess();

        var sheet = AttendanceSheet.Open(session, day.Id, [], during).ShouldBeSuccess();

        sheet.PresumeGiven(day.Schedule.EndsAt.AddDays(7)).ShouldContainError(AttendanceSheetErrorCodes.AlreadyHasOutcome);
        sheet.Outcome!.Kind.Should().Be("Interrupted");
        sheet.Outcome.SaysTheOccurrenceWasGiven.Should().BeFalse();
    }

    /// <summary>
    /// No code completes a session or presumes a day except the settlement of the attendance.
    /// </summary>
    [Fact]
    [ArchitectureRule("0145",
        "A day of a session is proven by the attendance sheet its trainer closes, a day nobody attests is presumed given seven days after it ends, and a session is `Completed` once every one of its days has an outcome")]
    public void NoCode_CompletesASessionOrPresumesADayExceptTheAttendanceSettlement()
    {
        var settlement = typeof(AttendanceSettlement).FullName;

        CallsOutside(
                settlement,
                (nameof(TrainingSession), nameof(TrainingSession.Complete)),
                (nameof(AttendanceSheet), nameof(AttendanceSheet.PresumeGiven)))
            .Select(call =>
                $"{call.Caller} calls {call.Called}. A person attests a day, and never a session: only " +
                $"{nameof(AttendanceSettlement)} presumes a day or completes a session (ADR 0145)")
            .ShouldHold();

        AttendanceSheet.PresumptionDelay.Should().Be(TimeSpan.FromDays(7), "a day nobody attests is presumed given seven days after it ends");
        TrainingSessionStatus.FromName("Completed").Should().Be(TrainingSessionStatus.Completed);
    }

    /// <summary>
    /// A sheet is opened by three things only: the trainer's first gesture, a cancellation, and the
    /// settlement.
    /// </summary>
    [Fact]
    [ArchitectureRule("0149",
        "A sheet is opened by its trainer's first gesture on a day that has begun, by the cancellation of a session for each day it held, or by the settlement for a day it presumes")]
    public void NoCode_OpensASheetExceptTheTrainersGestureTheCancellationAndTheSettlement()
    {
        var allowed = new[]
        {
            "TrainingHub.Shared.Scheduling.Application.Changes.AttendanceChange",
            typeof(OpenSheetsForBegunOccurrencesWhenTrainingSessionCanceledDomainEventHandler).FullName,
            typeof(AttendanceSettlement).FullName,
        };

        var calls = new[] { nameof(AttendanceSheet.Open), nameof(AttendanceSheet.OpenToPresume) }
            .SelectMany(method => CompiledCalls.To(Solution.Backend, nameof(AttendanceSheet), method)
                .Select(caller => (caller.Owner, Caller: $"{caller.Owner}.{caller.Name}", Called: $"{nameof(AttendanceSheet)}.{method}")))
            .ToList();

        calls.Where(call => !allowed.Contains(call.Owner))
            .Select(call => $"{call.Caller} calls {call.Called}. Only the trainer's gesture, a cancellation and the settlement open a sheet (ADR 0149)")
            .ShouldHold();

        calls.Select(call => call.Owner).Distinct().Should().BeEquivalentTo(
            allowed, "each of the three opens a sheet; a rule that finds one of them silent checks nothing");
    }

    /// <summary>
    /// A sheet moves only with its day, through the handler of the day's reschedule.
    /// </summary>
    [Fact]
    [ArchitectureRule("0150",
        "A sheet keeps the schedule of its day: when a day is rescheduled after its sheet was opened, the sheet moves with it in the save that moved the day, and the marks already taken stay")]
    public void NoCode_MovesASheetExceptTheRescheduleOfItsDay()
        => CallsOutside(
                typeof(RescheduleTheSheetWhenTrainingOccurrenceRescheduledDomainEventHandler).FullName,
                (nameof(AttendanceSheet), nameof(AttendanceSheet.Reschedule)))
            .Select(call =>
                $"{call.Caller} calls {call.Called}. A sheet follows its day and nothing else: only " +
                $"{nameof(RescheduleTheSheetWhenTrainingOccurrenceRescheduledDomainEventHandler)} moves it (ADR 0150)")
            .ShouldHold();

    // Who calls one of the named behaviors without being the named owner. Every behavior has to be
    // called by somebody: one that nothing calls would be checked by nothing.
    private static IEnumerable<(string Caller, string Called)> CallsOutside(
        string? owner, params (string Type, string Method)[] behaviors)
    {
        var calls = behaviors
            .SelectMany(behavior => CompiledCalls.To(Solution.Backend, behavior.Type, behavior.Method)
                .Select(caller => (caller.Owner, Caller: $"{caller.Owner}.{caller.Name}", Called: $"{behavior.Type}.{behavior.Method}")))
            .ToList();

        calls.Select(call => call.Called).Distinct().Should().BeEquivalentTo(
            behaviors.Select(behavior => $"{behavior.Type}.{behavior.Method}"),
            "the named owner calls each; a rule that finds no caller checks nothing");

        return calls.Where(call => call.Owner != owner).Select(call => (call.Caller, call.Called));
    }

    /// <summary>Both stacks use a single correction path that needs only the attendance sheet.</summary>
    [Fact]
    [ArchitectureRule("0146", "Only the sheet workflow may replace an existing mark on behalf of an administrator")]
    [ArchitectureRule("0169", "Administrative correction stays independent of session ownership and the trainer deadline")]
    public void AdministrativeCorrectionsNeedOnlyTheExistingSheet()
    {
        var workflow = typeof(TrainingHub.Shared.Scheduling.Application.Changes.AdministrativeAttendanceChange);
        CallsOutside(workflow.FullName,
                (nameof(AttendanceSheet), nameof(AttendanceSheet.CorrectMarkByAdministrator)),
                (nameof(AttendanceSheet), nameof(AttendanceSheet.CorrectTaughtMinutesByAdministrator)))
            .Select(call => $"{call.Caller} bypasses the administrative correction workflow")
            .ShouldHold();

        foreach (var method in workflow.GetMethods().Where(method => method.IsStatic))
        {
            var repositories = method.GetParameters().Select(parameter => parameter.ParameterType)
                .Where(type => type.Name.EndsWith("Repository", StringComparison.Ordinal));
            repositories.Should().Equal(typeof(IAttendanceSheetRepository));
        }

        var (session, _) = Sessions.Published();
        var schedule = session.Occurrences.Single().Schedule;
        var deadline = schedule.EndsAt.AddDays(7);
        AttendanceMark.CanCorrectAsAdministrator(schedule, OccurrenceOutcome.PresumedGiven(deadline), deadline).Should().BeTrue();
    }

    /// <summary>
    /// A missing mark has one party able to record it at any instant: the trainer until the window
    /// closes, then the administration, and only to answer the participant who asked.
    /// </summary>
    [Fact]
    [ArchitectureRule("0198", "Once the trainer's recording window has closed, accepting a participant's pending request supplies the mark nobody recorded")]
    public async Task AFirstMarkFromAdministration_AnswersAReviewOnceTheTrainersWindowClosed()
    {
        CallsOutside(typeof(TrainingHub.Shared.Scheduling.Application.Changes.AdministrativeAttendanceChange).FullName,
                (nameof(AttendanceSheet), nameof(AttendanceSheet.DecideAttendanceReview)))
            .Select(call => $"{call.Caller} decides a review outside the administrative workflow")
            .ShouldHold();

        var (session, _) = Sessions.Published();
        var day = session.Occurrences.Single();
        var enrollment = (await EnrollmentDomainService.EnrollAsync(session, EnrollmentId.Generate(), UserId.Generate(), null,
            DeliveryChoice.Onsite, new ParticipantVerifications(), new EnrollmentQuestions(), Moments.Now)).ShouldBeSuccess();
        var deadline = day.Schedule.EndsAt.AddDays(7);
        var given = OccurrenceOutcome.Given(day.Schedule.EndsAt);
        foreach (var now in new[] { day.Schedule.EndsAt, deadline.AddTicks(-1), deadline, deadline.AddTicks(1) })
        {
            AttendanceMark.CanSupplyOnReview(day.Schedule, given, now).Should().Be(now >= deadline);
            AttendanceMark.CanSupplyOnReview(day.Schedule, given, now).Should().NotBe(AttendanceMark.CanRecord(day.Schedule, given, now));
        }

        AttendanceMark.CanSupplyOnReview(day.Schedule, OccurrenceOutcome.Interrupted(day.Schedule.StartsAt), deadline).Should().BeFalse();
        var sheet = AttendanceSheet.Open(session, day.Id, [enrollment], day.Schedule.StartsAt).ShouldBeSuccess();
        sheet.CorrectMarkByAdministrator(enrollment.Id, AttendanceMark.Absent, AttendanceMark.Present,
                AttendanceCorrectionReason.Create("Signed register").ShouldBeSuccess(), UserId.Generate(), deadline)
            .ShouldContainError(AttendanceSheetErrorCodes.InvalidCorrection);
    }

    /// <summary>The occurrence controls both edits to a mark and private observations.</summary>
    [Fact]
    [ArchitectureRule("0168", "Attendance recording closes exactly seven days after the occurrence ends")]
    public void AttendanceRecordingUsesTheCurrentOccurrenceWindow()
    {
        var (session, _) = Sessions.Published();
        var schedule = session.Occurrences.Single().Schedule;
        var end = schedule.EndsAt;
        var deadline = end.AddDays(7);
        var given = OccurrenceOutcome.Given(end);
        AttendanceMark.CanRecord(schedule, null, schedule.StartsAt.AddTicks(-1)).Should().BeFalse();
        AttendanceMark.CanRecord(schedule, null, schedule.StartsAt).Should().BeTrue();
        AttendanceMark.CanRecord(schedule, given, deadline.AddTicks(-1)).Should().BeTrue();
        AttendanceMark.CanRecord(schedule, given, deadline).Should().BeFalse();
        AttendanceMark.CanRecord(schedule, null, deadline.AddTicks(1)).Should().BeFalse();
        AttendanceMark.CanRecord(schedule, OccurrenceOutcome.Interrupted(schedule.StartsAt), end).Should().BeFalse();
        AttendanceMark.CanRecord(schedule, OccurrenceOutcome.NotGiven(NotGivenCause.Other, null, end), end).Should().BeFalse();
        AttendanceMark.CanRecord(schedule, OccurrenceOutcome.PresumedGiven(deadline), deadline).Should().BeFalse();
    }

    /// <summary>Completion must leave the trainer the full window for each occurrence.</summary>
    [Fact]
    [ArchitectureRule("0148", "only the occurrence clock closes grading on a completed session")]
    [ArchitectureRule("0167", "a grade and its explanation have independent thresholds")]
    public void EvaluationUsesTheOccurrenceClockAndDistinctThresholds()
    {
        var (session, _) = Sessions.Published();
        var day = session.Occurrences.Single();
        var sheet = AttendanceSheet.Open(session, day.Id, [], day.Schedule.StartsAt).ShouldBeSuccess();
        var limit = day.Schedule.EndsAt.AddDays(7);
        OccurrenceEvaluation.IsOpenAt(TrainingSessionStatus.Completed, sheet.Schedule, limit.AddTicks(-1)).Should().BeTrue();
        OccurrenceEvaluation.IsOpenAt(TrainingSessionStatus.Completed, sheet.Schedule, limit).Should().BeFalse();
        var grade = EvaluationScore.Create(3).ShouldBeSuccess();
        grade.IsNegative.Should().BeFalse();
        grade.RequiresComment.Should().BeTrue();
        EvaluationScore.Create(6).ShouldBeSuccess().RequiresComment.Should().BeFalse();
    }
}
