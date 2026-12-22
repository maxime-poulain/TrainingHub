using AwesomeAssertions;
using TrainingHub.Shared.Common.Errors;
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
/// The survey of a completed session: who may answer, once, until when, and what can be read of it (ADR 0204).
/// </summary>
public sealed class FeedbackSurveyTests
{
    private static readonly DateTimeOffset CompletedAt = Moments.Now.AddDays(40);
    private static readonly DateTimeOffset ClosesAt = CompletedAt.AddDays(14);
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

        var result = survey.Answer(enrollment, sheets, Surveys.Answer(4), CompletedAt.AddTicks(ticks));

        if (accepted)
        {
            result.ShouldBeSuccess();
            survey.Tally.AnswerCount.Should().Be(1);
        }
        else
        {
            ShouldBeRefusedUntouched(result, FeedbackSurveyErrorCodes.Closed, survey);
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

        var result = survey.Answer(enrollment, sheets, Surveys.Answer(4), CompletedAt);

        FeedbackSurvey.Invites(enrollment, sheets).Should().Be(accepted);
        if (accepted)
        {
            result.ShouldBeSuccess();
        }
        else
        {
            ShouldBeRefusedUntouched(result, FeedbackSurveyErrorCodes.NotInvited, survey);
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

        var result = survey.Answer(enrollment, sheets, Surveys.Answer(4), CompletedAt);

        missed.Entries.Should().BeEmpty("nobody on break is expected");
        FeedbackSurvey.Invites(enrollment, sheets).Should().Be(accepted);
        if (accepted)
        {
            result.ShouldBeSuccess();
        }
        else
        {
            ShouldBeRefusedUntouched(result, FeedbackSurveyErrorCodes.NotInvited, survey);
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

        ShouldBeRefusedUntouched(survey.Answer(enrollment, sheets, Surveys.Answer(4), CompletedAt),
            FeedbackSurveyErrorCodes.NotInvited, survey);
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

        ShouldBeRefusedUntouched(survey.Answer(absent, sheets, Surveys.Answer(4), CompletedAt),
            FeedbackSurveyErrorCodes.NotInvited, survey);
        ShouldBeRefusedUntouched(
            survey.Answer(elsewhere, [Surveys.GivenClass(other, 0, AttendanceMark.Present, elsewhere)], Surveys.Answer(4), CompletedAt),
            FeedbackSurveyErrorCodes.NotInvited, survey);
    }

    /// <summary>AC-ENR-76. A second answer from the same enrollment is refused, and the first one stands.</summary>
    [Fact]
    public void Answer_Twice_CountsOnce()
    {
        var enrollment = Surveys.Enroll(_session);
        var sheets = Attended(AttendanceMark.Present, enrollment);
        var survey = Opened();
        survey.Answer(enrollment, sheets, Surveys.Answer(5), CompletedAt).ShouldBeSuccess();
        var first = survey.Tally;

        survey.Answer(enrollment, sheets, Surveys.Answer(1), CompletedAt.AddDays(1))
            .ShouldContainError(FeedbackSurveyErrorCodes.AlreadyAnswered);

        survey.Tally.Should().Be(first);
        survey.Receipts.Enrollments.Should().Equal(enrollment.Id);
    }

    /// <summary>
    /// A mark corrected while the survey is open gives or takes away the right to answer. An answer already
    /// given stays, because nothing can find it.
    /// </summary>
    [Fact]
    public void Answer_FollowsTheMarkAsCorrected_AndKeepsWhatWasGiven()
    {
        var first = Surveys.Enroll(_session);
        var second = Surveys.Enroll(_session);
        var sheet = Surveys.GivenClass(_session, 0, AttendanceMark.Present, first, second);
        var survey = Opened();
        survey.Answer(first, [sheet], Surveys.Answer(5), CompletedAt).ShouldBeSuccess();

        Correct(sheet, first, AttendanceMark.Present, AttendanceMark.Absent);
        Correct(sheet, second, AttendanceMark.Present, AttendanceMark.Absent);

        survey.Tally.AnswerCount.Should().Be(1);
        survey.Answer(second, [sheet], Surveys.Answer(5), CompletedAt).ShouldContainError(FeedbackSurveyErrorCodes.NotInvited);
        Correct(sheet, second, AttendanceMark.Absent, AttendanceMark.Late);
        survey.Answer(second, [sheet], Surveys.Answer(5), CompletedAt).ShouldBeSuccess();
    }

    /// <summary>
    /// AC-ENR-77. The survey keeps totals and who has answered, in an order that says nothing about when. No event
    /// leaves, because it would say who answered and when.
    /// </summary>
    [Fact]
    public void Answers_LeaveTotalsAndSortedReceipts_AndNoEvent()
    {
        var enrollments = Enumerable.Range(0, 6).Select(_ => Surveys.Enroll(_session)).ToArray();
        var sheets = Attended(AttendanceMark.Present, enrollments);
        var survey = Opened();

        foreach (var enrollment in enrollments.OrderByDescending(enrollment => enrollment.Id.Value))
        {
            survey.Answer(enrollment, sheets, Surveys.Answer(5, 4, 3, 2), CompletedAt).ShouldBeSuccess();
        }

        survey.Receipts.Enrollments.Select(id => id.Value).Should().HaveCount(6).And.BeInAscendingOrder();
        survey.Tally.Should().BeEquivalentTo(new
        {
            AnswerCount = 6,
            ContentPoints = 30,
            TrainerPoints = 24,
            OrganizationPoints = 18,
            RecommendationPoints = 12
        });
        survey.DomainEvents.Should().BeEmpty();
    }

    /// <summary>AC-ENR-78. Nothing is read before the survey closes, then four answers are too few and five are enough.</summary>
    [Theory]
    [InlineData(0, 0, false)]
    [InlineData(4, 0, false)]
    [InlineData(5, 0, true)]
    [InlineData(5, -1, false)]
    public void Averages_DependOnTheClosingAndOnFiveAnswers(int answers, long ticksAfterClosing, bool readable)
    {
        var tally = Enumerable.Range(0, answers).Aggregate(FeedbackTally.Empty, (sum, _) => sum.With(Surveys.Answer(4)));

        var result = FeedbackAverages.Create(tally, ClosesAt, ClosesAt.AddTicks(ticksAfterClosing));

        if (readable)
        {
            result.ShouldBeSuccess().Content.Should().Be(4m);
        }
        else
        {
            result.ShouldContainError(ticksAfterClosing < 0 ? FeedbackSurveyErrorCodes.StillOpen : FeedbackSurveyErrorCodes.TooFewAnswers);
        }
    }

    /// <summary>Each theme has its own average, to one decimal.</summary>
    [Fact]
    public void Averages_KeepEachThemeToOneDecimal()
    {
        var tally = new[] { 5, 5, 4, 4, 4, 3 }.Aggregate(FeedbackTally.Empty, (sum, rating) => sum.With(Surveys.Answer(rating, 5, 1, 6 - rating)));

        var read = FeedbackAverages.Create(tally, ClosesAt, ClosesAt).ShouldBeSuccess();

        read.Content.Should().Be(4.2m);
        read.Trainer.Should().Be(5m);
        read.Organization.Should().Be(1m);
        read.Recommendation.Should().Be(1.8m);
    }

    /// <summary>Totals no set of ratings can give are refused, theme by theme.</summary>
    [Theory]
    [InlineData(0, 0, true)]
    [InlineData(2, 2, true)]
    [InlineData(2, 10, true)]
    [InlineData(2, 1, false)]
    [InlineData(2, 11, false)]
    [InlineData(-1, -1, false)]
    public void Tally_RebuiltFromTotals_MustAgreeWithItsCount(int answers, int points, bool valid)
    {
        var fair = Math.Max(answers, 0) * 3;
        var results = new[]
        {
            FeedbackTally.Create(answers, points, points, points, points),
            FeedbackTally.Create(answers, fair, fair, fair, points)
        };

        foreach (var result in results)
        {
            if (valid)
            {
                result.ShouldBeSuccess().AnswerCount.Should().Be(answers);
            }
            else
            {
                result.ShouldContainError(FeedbackSurveyErrorCodes.InvalidTally);
            }
        }
    }

    /// <summary>An enrollment has one receipt, so a list that repeats one is refused.</summary>
    [Fact]
    public void Receipts_WithOneEnrollmentTwice_AreRefused()
    {
        var enrollment = EnrollmentId.Generate();

        AnswerReceipts.Create([enrollment, enrollment]).ShouldContainError(FeedbackSurveyErrorCodes.AlreadyAnswered);
    }

    /// <summary>A rating is one of the five steps of the scale, in every theme.</summary>
    [Theory]
    [InlineData(1, true)]
    [InlineData(5, true)]
    [InlineData(0, false)]
    [InlineData(6, false)]
    public void Ratings_GoFromOneToFive(int rating, bool valid)
    {
        int[][] answers = [[rating, 3, 3, 3], [3, rating, 3, 3], [3, 3, rating, 3], [3, 3, 3, rating]];

        foreach (var answer in answers)
        {
            var result = FeedbackAnswer.Create(answer[0], answer[1], answer[2], answer[3]);
            if (valid)
            {
                result.ShouldBeSuccess();
            }
            else
            {
                result.ShouldContainError(FeedbackSurveyErrorCodes.InvalidRating);
            }
        }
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

    private static void ShouldBeRefusedUntouched(Shared.Common.Results.Result result, ErrorCode code, FeedbackSurvey survey)
    {
        result.ShouldContainError(code);
        survey.Tally.Should().Be(FeedbackTally.Empty);
        survey.Receipts.Enrollments.Should().BeEmpty();
    }
}
