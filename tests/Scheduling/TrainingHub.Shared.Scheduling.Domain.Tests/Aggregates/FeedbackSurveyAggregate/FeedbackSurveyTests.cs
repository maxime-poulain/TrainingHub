using AwesomeAssertions;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.AttendanceSheetAggregate;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.AttendanceSheetAggregate.ValueObjects;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.EnrollmentAggregate;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.FeedbackSurveyAggregate;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.FeedbackSurveyAggregate.ValueObjects;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.TrainingSessionAggregate;
using TrainingHub.Shared.Scheduling.Domain.Tests.Helpers;
using Xunit;

namespace TrainingHub.Shared.Scheduling.Domain.Tests.Aggregates.FeedbackSurveyAggregate;

/// <summary>
/// The survey of a completed session: who may answer, until when, and what can be read of it (ADR 0220).
/// </summary>
public sealed class FeedbackSurveyTests
{
    private static readonly DateTimeOffset CompletedAt = Moments.Now.AddDays(40);
    private readonly TrainingSession _session = Sessions.PublishedOverTwoDays().Session;

    /// <summary>AC-ENR-75. Answers are accepted from the completion until just before the fourteenth day ends.</summary>
    [Theory]
    [InlineData(0, true)]
    [InlineData((14 * TimeSpan.TicksPerDay) - 1, true)]
    [InlineData(14 * TimeSpan.TicksPerDay, false)]
    [InlineData((14 * TimeSpan.TicksPerDay) + 1, false)]
    public void Answer_AroundTheDeadline_IsAcceptedOnlyBeforeIt(long ticks, bool accepted)
    {
        var enrollment = Surveys.Enroll(_session);
        var sheets = Attended(AttendanceMark.Present, enrollment);
        var survey = Opened();

        var result = survey.Admits(enrollment, sheets, CompletedAt.AddTicks(ticks));

        if (accepted)
        {
            result.ShouldBeSuccess();
        }
        else
        {
            result.ShouldContainError(FeedbackSurveyErrorCodes.Closed);
        }
    }

    /// <summary>A session that is not completed has no survey.</summary>
    [Fact]
    public void Open_BeforeTheCompletion_IsRefused()
        => FeedbackSurvey.Open(_session, CompletedAt).ShouldContainError(FeedbackSurveyErrorCodes.SessionNotCompleted);

    /// <summary>AC-ENR-75. One class present or late is enough, and an absence at every class is not.</summary>
    [Theory]
    [InlineData(nameof(AttendanceMark.Present), true)]
    [InlineData(nameof(AttendanceMark.Late), true)]
    [InlineData(nameof(AttendanceMark.Absent), false)]
    public void Answer_DependsOnOneAttendedClass(string mark, bool accepted)
    {
        var enrollment = Surveys.Enroll(_session);
        var sheets = new[]
        {
            Surveys.GivenClass(_session, 0, AttendanceMark.Absent, enrollment),
            Surveys.GivenClass(_session, 1, AttendanceMark.Parse(mark).ShouldBeSuccess(), enrollment)
        };
        var survey = Opened();

        var result = survey.Admits(enrollment, sheets, CompletedAt);

        FeedbackSurvey.Invites(enrollment, sheets).Should().Be(accepted);
        if (accepted)
        {
            result.ShouldBeSuccess();
        }
        else
        {
            result.ShouldContainError(FeedbackSurveyErrorCodes.NotInvited);
        }
    }

    /// <summary>
    /// AC-ENR-75. A class missed on break is no presence and takes none away: one class attended outside the break
    /// invites, and none invites nobody.
    /// </summary>
    [Theory]
    [InlineData(nameof(AttendanceMark.Present), true)]
    [InlineData(nameof(AttendanceMark.Late), true)]
    [InlineData(nameof(AttendanceMark.Absent), false)]
    public void Answer_AfterABreak_DependsOnTheClassesAttended(string mark, bool accepted)
    {
        var session = Sessions.PublishedWeekly(3).Session;
        var enrollment = Surveys.Enroll(session);
        Surveys.TakeBreak(session, enrollment, 1);
        var missed = Surveys.GivenClass(session, 1, AttendanceMark.Present, enrollment);
        AttendanceSheet[] sheets =
        [
            Surveys.GivenClass(session, 0, AttendanceMark.Parse(mark).ShouldBeSuccess(), enrollment),
            missed,
            Surveys.GivenClass(session, 2, AttendanceMark.Absent, enrollment)
        ];
        Surveys.Complete(session);
        var survey = FeedbackSurvey.Open(session, CompletedAt).ShouldBeSuccess();

        var result = survey.Admits(enrollment, sheets, CompletedAt);

        missed.Entries.Should().BeEmpty("nobody on break is expected");
        FeedbackSurvey.Invites(enrollment, sheets).Should().Be(accepted);
        if (accepted)
        {
            result.ShouldBeSuccess();
        }
        else
        {
            result.ShouldContainError(FeedbackSurveyErrorCodes.NotInvited);
        }
    }

    /// <summary>A class given back by an early return counts like any other once it is attended.</summary>
    [Fact]
    public void Invites_AfterAnEarlyReturn_CountsTheClassGivenBack()
    {
        var session = Sessions.PublishedWeekly(3).Session;
        var enrollment = Surveys.Enroll(session);
        Surveys.TakeBreak(session, enrollment, 1);
        var absent = Surveys.GivenClass(session, 0, AttendanceMark.Absent, enrollment);
        EnrollmentDomainService.ReturnFromBreak(session, enrollment, Moments.Now.AddDays(32)).ShouldBeSuccess();

        FeedbackSurvey.Invites(enrollment, [absent]).Should().BeFalse();
        FeedbackSurvey.Invites(enrollment, [absent, Surveys.GivenClass(session, 1, AttendanceMark.Present, enrollment)])
            .Should().BeTrue();
    }

    /// <summary>A class nobody marked, or that was not given, attests no presence.</summary>
    [Fact]
    public void Answer_WithoutAnAttestedPresence_IsRefused()
    {
        var enrollment = Surveys.Enroll(_session);
        var day = _session.Occurrences.OrderBy(occurrence => occurrence.FirstStart).First();
        var unmarked = AttendanceSheet.Open(_session, day.Id, [enrollment], day.Schedule.StartsAt).ShouldBeSuccess();
        var notGiven = AttendanceSheet.Open(_session, day.Id, [enrollment], day.Schedule.StartsAt).ShouldBeSuccess();
        notGiven.RecordMark(enrollment.Id, AttendanceMark.Present, UserId.Generate(), day.Schedule.StartsAt).ShouldBeSuccess();
        notGiven.DeclareNotGiven(NotGivenCause.Other, null, day.Schedule.EndsAt).ShouldBeSuccess();

        FeedbackSurvey.Invites(enrollment, []).Should().BeFalse();
        FeedbackSurvey.Invites(enrollment, [unmarked]).Should().BeFalse();
        FeedbackSurvey.Invites(enrollment, [notGiven]).Should().BeFalse();
    }

    /// <summary>A participant who left before the end no longer holds a confirmed enrollment, whatever they attended.</summary>
    [Fact]
    public void Answer_AfterLeavingTheSession_IsRefused()
    {
        var enrollment = Surveys.Enroll(_session);
        var sheets = Attended(AttendanceMark.Present, enrollment);
        var secondDay = _session.Occurrences.Max(occurrence => occurrence.FirstStart);
        EnrollmentDomainService.Leave(_session, enrollment, secondDay.AddHours(-1)).ShouldBeSuccess();
        var survey = Opened();

        survey.Admits(enrollment, sheets, CompletedAt).ShouldContainError(FeedbackSurveyErrorCodes.NotInvited);
    }

    /// <summary>Another participant's presence, or an enrollment in another session, gives no right to answer.</summary>
    [Fact]
    public void Answer_WithAnotherParticipantsOrSessionsAttendance_IsRefused()
    {
        var attended = Surveys.Enroll(_session);
        var sheets = Attended(AttendanceMark.Present, attended);
        var absent = Surveys.Enroll(_session);
        var other = Sessions.PublishedOverTwoDays().Session;
        var elsewhere = Surveys.Enroll(other);
        var survey = Opened();

        survey.Admits(absent, sheets, CompletedAt).ShouldContainError(FeedbackSurveyErrorCodes.NotInvited);
        survey.Admits(elsewhere, [Surveys.GivenClass(other, 0, AttendanceMark.Present, elsewhere)], CompletedAt)
            .ShouldContainError(FeedbackSurveyErrorCodes.NotInvited);
    }

    /// <summary>
    /// AC-ENR-93. A mark corrected while the survey is open gives or takes away the right to answer. An answer already
    /// given stays, and its author can still change it.
    /// </summary>
    [Fact]
    public void Answer_FollowsTheMarkAsCorrected_AndKeepsWhatWasGiven()
    {
        var first = Surveys.Enroll(_session);
        var second = Surveys.Enroll(_session);
        var sheet = Surveys.GivenClass(_session, 0, AttendanceMark.Present, first, second);
        var survey = Opened();
        var given = Surveys.Answered(survey, first, [sheet], CompletedAt);

        Correct(sheet, first, AttendanceMark.Present, AttendanceMark.Absent);
        Correct(sheet, second, AttendanceMark.Present, AttendanceMark.Absent);

        given.Change(survey, Surveys.Review(2), Surveys.Review(2), null, CompletedAt).ShouldBeSuccess();
        survey.Admits(second, [sheet], CompletedAt).ShouldContainError(FeedbackSurveyErrorCodes.NotInvited);
        Correct(sheet, second, AttendanceMark.Absent, AttendanceMark.Late);
        survey.Admits(second, [sheet], CompletedAt).ShouldBeSuccess();
    }

    /// <summary>AC-ENR-78. One answer is enough, and nobody having answered is no average rather than zero.</summary>
    [Fact]
    public void Averages_ExistFromTheFirstAnswer()
    {
        FeedbackAverages.Create(0, 0, 0).ShouldContainError(FeedbackSurveyErrorCodes.NoAnswers);

        FeedbackAverages.Create(1, 5, 3).ShouldBeSuccess().Should().BeEquivalentTo(new { Trainer = 5m, Training = 3m });
    }

    /// <summary>The trainer and the training each have their own average, to one decimal, a half rounded up.</summary>
    [Fact]
    public void Averages_KeepEachSubjectToOneDecimal()
    {
        var read = FeedbackAverages.Create(20, 85, 81).ShouldBeSuccess();

        read.Trainer.Should().Be(4.3m, "85 stars from 20 answers make 4.25");
        read.Training.Should().Be(4.1m, "81 stars from 20 answers make 4.05");
        read.Should().Be(FeedbackAverages.Create(20, 85, 81).ShouldBeSuccess());
    }

    private FeedbackSurvey Opened()
    {
        Surveys.Complete(_session);
        return FeedbackSurvey.Open(_session, CompletedAt).ShouldBeSuccess();
    }

    private AttendanceSheet[] Attended(AttendanceMark mark, params Enrollment[] enrollments)
        => [Surveys.GivenClass(_session, 0, mark, enrollments)];

    private static void Correct(AttendanceSheet sheet, Enrollment enrollment, AttendanceMark from, AttendanceMark to)
        => sheet.CorrectMarkByAdministrator(enrollment.Id, from, to,
            AttendanceCorrectionReason.Create("Signed register").ShouldBeSuccess(), UserId.Generate(), CompletedAt).ShouldBeSuccess();
}
