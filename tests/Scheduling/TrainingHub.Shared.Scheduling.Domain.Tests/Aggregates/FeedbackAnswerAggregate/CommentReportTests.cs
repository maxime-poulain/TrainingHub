using AwesomeAssertions;
using TrainingHub.Shared.Common.Errors;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.AttendanceSheetAggregate.ValueObjects;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.AuthorSearchAggregate;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.AuthorSearchAggregate.ValueObjects;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.FeedbackAnswerAggregate;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.FeedbackAnswerAggregate.ValueObjects;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.FeedbackSurveyAggregate;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.RemovedAnswerAggregate;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.RemovedAnswerAggregate.DomainEvents;
using TrainingHub.Shared.Scheduling.Domain.Tests.Helpers;
using Xunit;

namespace TrainingHub.Shared.Scheduling.Domain.Tests.Aggregates.FeedbackAnswerAggregate;

/// <summary>
/// Reporting a comment, deciding about it and the search for its author (ADR 0222).
/// </summary>
public sealed class CommentReportTests
{
    private const string Insult = "What an idiot.";
    private const string Fair = "Too theoretical.";
    private static readonly DateTimeOffset CompletedAt = Moments.Now.AddDays(40);
    private static readonly DateTimeOffset ReportedAt = CompletedAt.AddDays(1);
    private static readonly UserId Administrator = UserId.Generate();
    private readonly FeedbackSurvey _survey;
    private readonly FeedbackAnswer _answer;

    /// <summary>One answer, with a comment on the trainer and another on the training.</summary>
    public CommentReportTests()
    {
        var session = Sessions.PublishedOverTwoDays().Session;
        var enrollment = Surveys.Enroll(session);
        var sheet = Surveys.GivenClass(session, 0, AttendanceMark.Present, enrollment);
        Surveys.Complete(session);
        _survey = FeedbackSurvey.Open(session, CompletedAt).ShouldBeSuccess();
        _answer = Surveys.Answered(_survey, enrollment, [sheet], CompletedAt, 1, 2, Insult, Fair);
    }

    /// <summary>AC-ENR-97. A reported comment stays where it is, and waits for a decision with its ground.</summary>
    [Fact]
    public void ReportComment_LeavesTheCommentReadable_UntilADecision()
    {
        _answer.ReportComment(_answer.TrainerCommentId, ReportGround.Insulting, ReportedAt).ShouldBeSuccess();

        _answer.TrainerReview.Should().Be(Surveys.Review(1, Insult));
        _answer.Reports.Should().ContainSingle().Which.Should().BeEquivalentTo(new
        {
            Subject = ReviewSubject.Trainer,
            Ground = ReportGround.Insulting,
            ReportedAt,
            Status = ReportStatus.Pending,
            DecidedBy = (UserId?)null,
            DecidedAt = (DateTimeOffset?)null
        });
        _answer.DomainEvents.Should().BeEmpty();
    }

    /// <summary>ENR-116. Whoever reports it again while it waits is answered the same, and the first report stands.</summary>
    [Fact]
    public void ReportComment_AlreadyWaiting_KeepsTheFirstReport()
    {
        _answer.ReportComment(_answer.TrainerCommentId, ReportGround.Insulting, ReportedAt).ShouldBeSuccess();

        _answer.ReportComment(_answer.TrainerCommentId, ReportGround.Discriminatory, ReportedAt.AddDays(1)).ShouldBeSuccess();
        _answer.ReportComment(_answer.TrainingCommentId, ReportGround.Discriminatory, ReportedAt).ShouldBeSuccess();

        _answer.Reports.Select(report => (report.Subject, report.Ground, report.ReportedAt)).Should().Equal(
            (ReviewSubject.Trainer, ReportGround.Insulting, ReportedAt),
            (ReviewSubject.Training, ReportGround.Discriminatory, ReportedAt));
    }

    /// <summary>ENR-115. Stars without a text cannot be reported, and neither can a comment that is no longer there.</summary>
    [Fact]
    public void ReportComment_WithoutAText_FindsNothing()
    {
        _answer.Change(_survey, Surveys.Review(1), Surveys.Review(2, Fair), null, CompletedAt).ShouldBeSuccess();

        _answer.ReportComment(_answer.TrainerCommentId, ReportGround.Insulting, ReportedAt).ShouldContainError(ErrorCodes.NotFound);
        _answer.ReportComment(FeedbackCommentId.Generate(), ReportGround.Insulting, ReportedAt).ShouldContainError(ErrorCodes.NotFound);

        _answer.Reports.Should().BeEmpty();
    }

    /// <summary>ENR-115. A ground is one of two words. A low rating is not among them.</summary>
    [Theory]
    [InlineData("LowRating")]
    [InlineData("insulting")]
    [InlineData("")]
    public void AnUnknownGround_IsRefused(string ground)
        => ReportGround.Choose(ground).ShouldContainError(FeedbackAnswerErrorCodes.UnknownGround);

    /// <summary>ENR-117. Nobody decides to wait.</summary>
    [Theory]
    [InlineData("Pending")]
    [InlineData("Deleted")]
    public void AnUnknownDecision_IsRefused(string decision)
        => ReportStatus.Decide(decision).ShouldContainError(FeedbackAnswerErrorCodes.UnknownDecision);

    /// <summary>
    /// AC-ENR-98. A removal takes the whole answer: what is left for the administration has both comments and all the
    /// stars, and says who decided and why.
    /// </summary>
    [Fact]
    public void Remove_KeepsTheWholeAnswerForTheAdministration()
    {
        var report = Reported();
        _answer.ReportComment(_answer.TrainingCommentId, ReportGround.Discriminatory, ReportedAt).ShouldBeSuccess();

        var removed = RemovedAnswer.Replace(_answer, report, Administrator, ReportedAt.AddHours(1)).ShouldBeSuccess();

        removed.Id.Value.Should().Be(report.Value, "its address in the administration does not change");
        removed.TrainingSessionId.Should().Be(_answer.TrainingSessionId);
        removed.EnrollmentId.Should().Be(_answer.EnrollmentId);
        removed.Author.Should().Be(_answer.Author);
        removed.AuthorIsForgotten.Should().BeFalse();
        removed.TrainerReview.Should().Be(Surveys.Review(1, Insult));
        removed.TrainingReview.Should().Be(Surveys.Review(2, Fair));
        removed.Subject.Should().Be(ReviewSubject.Trainer);
        removed.Ground.Should().Be(ReportGround.Insulting);
        removed.ReportedAt.Should().Be(ReportedAt);
        removed.RemovedBy.Should().Be(Administrator);
        removed.RemovedAt.Should().Be(ReportedAt.AddHours(1));
        removed.DomainEvents.Should().ContainSingle().Which.Should().Be(new AnswerRemovedDomainEvent(removed.Id));
        _answer.DomainEvents.Should().BeEmpty("an answer raises nothing of its own");
    }

    /// <summary>
    /// ENR-117. A comment the administration kept is not reported again as it stands. Once its author rewrites it, it can be.
    /// </summary>
    [Fact]
    public void KeepComment_HoldsForThatTextAlone()
    {
        var report = Reported();
        _answer.KeepComment(report, Administrator, ReportedAt).ShouldBeSuccess();

        _answer.TrainerReview.Comment.Should().Be(Insult);
        _answer.Reports.Should().ContainSingle().Which.Should().BeEquivalentTo(new
        {
            Status = ReportStatus.Kept,
            DecidedBy = Administrator,
            DecidedAt = ReportedAt
        });
        _answer.ReportComment(_answer.TrainerCommentId, ReportGround.Insulting, ReportedAt)
            .ShouldContainError(FeedbackAnswerErrorCodes.CommentKept);

        _answer.Change(_survey, Surveys.Review(5, Insult), Surveys.Review(2, Fair), null, ReportedAt).ShouldBeSuccess();
        _answer.Reports.Should().ContainSingle("the text is the one that was kept");
        _answer.Change(_survey, Surveys.Review(1, "Worse."), Surveys.Review(2, Fair), null, ReportedAt).ShouldBeSuccess();

        _answer.ReportComment(_answer.TrainerCommentId, ReportGround.Insulting, ReportedAt).ShouldBeSuccess();
        _answer.Reports.Should().ContainSingle().Which.Status.Should().Be(ReportStatus.Pending);
    }

    /// <summary>AC-ENR-99. A second decision is refused and changes nothing, whatever it says.</summary>
    [Fact]
    public void ASecondDecision_IsRefused()
    {
        var report = Reported();
        _answer.KeepComment(report, Administrator, ReportedAt).ShouldBeSuccess();

        RemovedAnswer.Replace(_answer, report, UserId.Generate(), ReportedAt.AddHours(1))
            .ShouldContainError(FeedbackAnswerErrorCodes.ReportAlreadyDecided);
        _answer.KeepComment(report, UserId.Generate(), ReportedAt.AddHours(1))
            .ShouldContainError(FeedbackAnswerErrorCodes.ReportAlreadyDecided);

        _answer.Reports.Single().DecidedBy.Should().Be(Administrator);
    }

    /// <summary>AC-ENR-103. Taking the comment away ends the report, so there is nothing left to decide.</summary>
    [Fact]
    public void Change_WithoutTheReportedComment_EndsItsReport()
    {
        var report = Reported();
        _answer.ReportComment(_answer.TrainingCommentId, ReportGround.Insulting, ReportedAt).ShouldBeSuccess();

        _answer.Change(_survey, Surveys.Review(1), Surveys.Review(2, Fair), null, ReportedAt).ShouldBeSuccess();

        RemovedAnswer.Replace(_answer, report, Administrator, ReportedAt).ShouldContainError(ErrorCodes.NotFound);
        _answer.KeepComment(report, Administrator, ReportedAt).ShouldContainError(ErrorCodes.NotFound);
        _answer.Reports.Should().ContainSingle().Which.Subject.Should().Be(ReviewSubject.Training);
    }

    /// <summary>ENR-116. Rewriting a reported comment does not escape the decision, which is taken on the new text.</summary>
    [Fact]
    public void Change_OfAReportedComment_LeavesTheReportWaiting()
    {
        var report = Reported();

        _answer.Change(_survey, Surveys.Review(1, "Still an idiot."), Surveys.Review(2, Fair), null, ReportedAt).ShouldBeSuccess();

        RemovedAnswer.Replace(_answer, report, Administrator, ReportedAt).ShouldBeSuccess()
            .TrainerReview.Comment.Should().Be("Still an idiot.");
    }

    /// <summary>ENR-120. Once its answer was removed, an enrollment gives no other one, not even stars.</summary>
    [Fact]
    public void Give_AfterARemoval_IsRefusedForThatSessionAlone()
    {
        var (survey, enrollment, sheets) = Surveys.Invited(_answer.Author, CompletedAt);
        var given = Surveys.Answered(survey, enrollment, sheets, CompletedAt, comment: Insult);
        var removed = Surveys.Removed(given, ReportedAt);

        FeedbackAnswer.Give(survey, enrollment, sheets, Surveys.Review(5), Surveys.Review(5), [removed], null, ReportedAt)
            .ShouldContainError(FeedbackAnswerErrorCodes.Removed);

        var (other, next, attended) = Surveys.Invited(_answer.Author, CompletedAt);
        FeedbackAnswer.Give(other, next, attended, Surveys.Review(5, "Fine."), Surveys.Review(5), [removed], null, ReportedAt)
            .ShouldBeSuccess().TrainerReview.Comment.Should().Be("Fine.");
    }

    /// <summary>
    /// ENR-122. The comment of an author retention forgot is removed all the same, and nobody is warned or found.
    /// </summary>
    [Fact]
    public void Remove_WithoutAnAuthor_WarnsNobody()
    {
        var report = Reported();
        _answer.AuthorIsForgotten.Should().BeFalse();
        _answer.UnlinkAuthor().ShouldBeSuccess();
        _answer.AuthorIsForgotten.Should().BeTrue();

        var removed = RemovedAnswer.Replace(_answer, report, Administrator, ReportedAt).ShouldBeSuccess();

        removed.Author.Should().BeNull();
        removed.EnrollmentId.Should().BeNull();
        removed.AuthorIsForgotten.Should().BeTrue();
        removed.DomainEvents.Should().BeEmpty();
        removed.TrainerReview.Comment.Should().Be(Insult);
        Search(removed).ShouldContainError(AuthorSearchErrorCodes.AuthorForgotten);
    }

    /// <summary>ENR-119. A removed answer forgets its author like any other. The enrollment leads to no account any more.</summary>
    [Fact]
    public void UnlinkAuthor_ForgetsWhoAnswered_AndRefusesTheSearch()
    {
        var removed = Surveys.Removed(_answer, ReportedAt);

        removed.UnlinkAuthor().ShouldBeSuccess();

        removed.Author.Should().BeNull();
        removed.AuthorIsForgotten.Should().BeTrue();
        removed.EnrollmentId.Should().Be(_answer.EnrollmentId);
        removed.TrainingSessionId.Should().Be(_answer.TrainingSessionId);
        Search(removed).ShouldContainError(AuthorSearchErrorCodes.AuthorForgotten);
    }

    /// <summary>AC-ENR-101. A search says who asked, when and why, and never whom it found.</summary>
    [Fact]
    public void ASearch_NamesTheRemovedAnswerAndWhoAsked()
    {
        var removed = Surveys.Removed(_answer, ReportedAt);

        var search = Search(removed).ShouldBeSuccess();

        search.RemovedAnswerId.Should().Be(removed.Id);
        search.RequestedBy.Should().Be(Administrator);
        search.RequestedAt.Should().Be(ReportedAt);
        search.Reason.Value.Should().Be("Complaint 12.");
    }

    /// <summary>AC-ENR-101. A reason has 1 to 500 characters once the spaces around it are gone.</summary>
    [Fact]
    public void AReason_HasFrom1To500Characters()
    {
        var longest = new string('a', 500);

        SearchReason.Create(" a ").ShouldBeSuccess().Value.Should().Be("a");
        SearchReason.Create($" {longest} ").ShouldBeSuccess().Value.Should().Be(longest);
        SearchReason.Create("  ").ShouldContainError(AuthorSearchErrorCodes.InvalidReason);
        SearchReason.Create(longest + "a").ShouldContainError(AuthorSearchErrorCodes.InvalidReason);
    }

    private CommentReportId Reported()
    {
        _answer.ReportComment(_answer.TrainerCommentId, ReportGround.Insulting, ReportedAt).ShouldBeSuccess();
        return _answer.Reports.Single().Id;
    }

    private static Shared.Common.Results.Result<AuthorSearch> Search(RemovedAnswer removed)
        => AuthorSearch.Record(
            AuthorSearchId.Generate(), removed, Administrator, SearchReason.Create("Complaint 12.").ShouldBeSuccess(), ReportedAt);
}
