using AwesomeAssertions;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.AttendanceSheetAggregate;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.AttendanceSheetAggregate.ValueObjects;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.EnrollmentAggregate;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.FeedbackAnswerAggregate;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.FeedbackAnswerAggregate.ValueObjects;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.FeedbackSurveyAggregate;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.TrainingSessionAggregate;
using TrainingHub.Shared.Scheduling.Domain.Tests.Helpers;
using Xunit;

namespace TrainingHub.Shared.Scheduling.Domain.Tests.Aggregates.FeedbackAnswerAggregate;

/// <summary>
/// One participant's answer: what it holds, until when it changes, and what is left once its author is forgotten
/// (ADR 0220).
/// </summary>
public sealed class FeedbackAnswerTests
{
    private static readonly DateTimeOffset CompletedAt = Moments.Now.AddDays(40);
    private static readonly DateTimeOffset ClosesAt = CompletedAt.AddDays(14);
    private readonly TrainingSession _session = Sessions.PublishedOverTwoDays().Session;

    /// <summary>
    /// ENR-111. The answer names its session, its enrollment and its author. No event leaves, because it would say who
    /// answered and when.
    /// </summary>
    [Fact]
    public void Give_ByAnInvitedParticipant_KeepsBothReviewsAndTheAuthor_WithoutAnEvent()
    {
        var (survey, enrollment, sheets) = Invited();

        var answer = FeedbackAnswer.Give(survey, enrollment, sheets,
            Surveys.Review(5, "Attentive, answers every question."), Surveys.Review(3), [], null, CompletedAt).ShouldBeSuccess();

        answer.TrainingSessionId.Should().Be(_session.Id);
        answer.EnrollmentId.Should().Be(enrollment.Id);
        answer.Author.Should().Be(enrollment.Participant);
        answer.TrainerReview.Should().Be(Surveys.Review(5, "Attentive, answers every question."));
        answer.TrainingReview.Should().Be(Surveys.Review(3));
        answer.DomainEvents.Should().BeEmpty();
    }

    /// <summary>The survey decides who may answer and until when, and its refusal is the answer's.</summary>
    [Fact]
    public void Give_WhenTheSurveyDoesNotAdmitIt_IsRefused()
    {
        var (survey, enrollment, sheets) = Invited();

        FeedbackAnswer.Give(survey, enrollment, sheets, Surveys.Review(5), Surveys.Review(3), [], null, ClosesAt)
            .ShouldContainError(FeedbackSurveyErrorCodes.Closed);
        FeedbackAnswer.Give(survey, enrollment, [], Surveys.Review(5), Surveys.Review(3), [], null, CompletedAt)
            .ShouldContainError(FeedbackSurveyErrorCodes.NotInvited);
    }

    /// <summary>
    /// AC-ENR-92. A change replaces the whole answer until just before the closing, a comment left out included. At the
    /// closing instant it is refused and nothing moves.
    /// </summary>
    [Fact]
    public void Change_ReplacesTheWholeAnswer_UntilTheClosing()
    {
        var (survey, enrollment, sheets) = Invited();
        var answer = Surveys.Answered(survey, enrollment, sheets, CompletedAt, comment: "Attentive.");

        answer.Change(survey, Surveys.Review(4), Surveys.Review(2, "Too short."), null, ClosesAt.AddTicks(-1)).ShouldBeSuccess();
        answer.Change(survey, Surveys.Review(1), Surveys.Review(1), null, ClosesAt).ShouldContainError(FeedbackSurveyErrorCodes.Closed);

        answer.TrainerReview.Should().Be(Surveys.Review(4));
        answer.TrainingReview.Should().Be(Surveys.Review(2, "Too short."));
        answer.DomainEvents.Should().BeEmpty();
    }

    /// <summary>ENR-114. The author becomes the answer's own key, which leads nowhere, and the reviews stay.</summary>
    [Fact]
    public void UnlinkAuthor_LeavesTheReviews_AndNamesNobody()
    {
        var (survey, enrollment, sheets) = Invited();
        var answer = Surveys.Answered(survey, enrollment, sheets, CompletedAt, comment: "Attentive.");

        answer.UnlinkAuthor().ShouldBeSuccess();

        answer.Author.Value.Should().Be(answer.Id.Value);
        answer.TrainerReview.Should().Be(Surveys.Review(5, "Attentive."));
    }

    /// <summary>AC-ENR-91. A rating is one of five stars, and zero does not exist.</summary>
    [Theory]
    [InlineData(0, false)]
    [InlineData(1, true)]
    [InlineData(5, true)]
    [InlineData(6, false)]
    public void Ratings_GoFromOneToFive(int stars, bool valid)
    {
        var result = SubjectReview.Create(stars, null);

        if (valid)
        {
            result.ShouldBeSuccess().Stars.Should().Be(stars);
        }
        else
        {
            result.ShouldContainError(FeedbackAnswerErrorCodes.InvalidRating);
        }
    }

    /// <summary>ENR-109. A comment loses the spaces around it, and a blank one is no comment.</summary>
    [Theory]
    [InlineData(null, null)]
    [InlineData("  \n ", null)]
    [InlineData("  Clear and patient. ", "Clear and patient.")]
    public void Comment_IsTrimmed_AndABlankOneIsNone(string? written, string? kept)
        => SubjectReview.Create(4, written).ShouldBeSuccess().Comment.Should().Be(kept);

    /// <summary>AC-ENR-91. 1,000 characters are accepted once the spaces around them are gone, and 1,001 are not.</summary>
    [Fact]
    public void Comment_HasAThousandCharactersAtMost()
    {
        var longest = new string('a', 1000);

        SubjectReview.Create(4, $" {longest} ").ShouldBeSuccess().Comment.Should().Be(longest);
        SubjectReview.Create(4, longest + "a").ShouldContainError(FeedbackAnswerErrorCodes.CommentTooLong);
    }

    private (FeedbackSurvey Survey, Enrollment Enrollment, AttendanceSheet[] Sheets) Invited()
    {
        var enrollment = Surveys.Enroll(_session);
        var sheets = new[] { Surveys.GivenClass(_session, 0, AttendanceMark.Present, enrollment) };
        Surveys.Complete(_session);
        return (FeedbackSurvey.Open(_session, CompletedAt).ShouldBeSuccess(), enrollment, sheets);
    }
}
