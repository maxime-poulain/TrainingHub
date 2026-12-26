using AwesomeAssertions;
using TrainingHub.DDDWithCqrs.Scheduling.Application.Features.AttendanceSheets.CorrectMark;
using TrainingHub.DDDWithCqrs.Scheduling.Application.Features.FeedbackAnswers.Delete;
using TrainingHub.DDDWithCqrs.Scheduling.Application.Features.FeedbackAnswers.GetByEnrollmentId;
using TrainingHub.DDDWithCqrs.Scheduling.Application.Features.FeedbackAnswers.Give;
using TrainingHub.DDDWithCqrs.Scheduling.Application.Features.FeedbackSurveys.GetByTrainingSessionId;
using TrainingHub.DDDWithCqrs.Scheduling.Tests.Helpers;
using TrainingHub.Shared;
using TrainingHub.Shared.Common;
using TrainingHub.Shared.Common.Errors;
using TrainingHub.Shared.Common.Pagination;
using TrainingHub.Shared.Common.Results;
using TrainingHub.Shared.Scheduling.Application.Changes;
using TrainingHub.Shared.Scheduling.Application.Dtos.Enrollments;
using TrainingHub.Shared.Scheduling.Application.Dtos.Feedback;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.EnrollmentAggregate;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.FeedbackAnswerAggregate;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.FeedbackSurveyAggregate;
using TrainingHub.Shared.Scheduling.Domain.Tests.Helpers;
using Xunit;

namespace TrainingHub.DDDWithCqrs.Scheduling.Tests.Handlers;

/// <summary>
/// The survey of a completed session through the commands and queries: one answer per invited enrollment, which its
/// author alone reads, changes and deletes, and averages for its trainer and the administration (ADR 0220).
/// </summary>
public sealed class FeedbackHandlerTests : IAsyncLifetime
{
    private static readonly DateTimeOffset CompletedAt = Moments.Now.AddDays(31);
    private static readonly DateTimeOffset ClosesAt = CompletedAt.AddDays(14);
    private TrainingSessionCommandTestFixture _fixture = null!;

    /// <summary>The save of a participant who lost to themselves in another tab.</summary>
    public static TheoryData<Exception> LostRaces =>
    [
        new ConcurrencyConflictException("lost", new InvalidOperationException()),
        new UniqueConstraintViolationException("lost", new InvalidOperationException())
    ];

    /// <summary>Builds the database this test runs against.</summary>
    public async Task InitializeAsync()
    {
        _fixture = await TrainingSessionCommandTestFixture.CreateAsync();
        _fixture.Now = CompletedAt;
    }

    /// <summary>Closes the connection, and the database with it.</summary>
    public async Task DisposeAsync() => await _fixture.DisposeAsync();

    /// <summary>
    /// AC-ENR-76 and AC-ENR-92. A present participant answers, and their second answer replaces the first until just
    /// before the closing, the comment left out included.
    /// </summary>
    [Fact]
    public async Task APresentParticipant_Answers_ThenReplacesTheirAnswer()
    {
        var surveyed = await _fixture.ASurveyedSessionAsync(1, CompletedAt);
        var author = surveyed.Present[0];
        _fixture.SignInAs(author);
        (await ReadEnrollmentAsync(author)).Feedback!.Answered.Should().BeFalse();
        (await ReadAnswerAsync(author)).Should().BeNull();

        (await AnswerAsync(author, 5, 3, " Attentive. ")).ShouldBeSuccess();
        (await ReadAnswerAsync(author)).Should().Be(
            new FeedbackAnswerDto(new SubjectReviewDto(5, "Attentive."), new SubjectReviewDto(3, null), ClosesAt, CanChange: true));

        _fixture.Now = ClosesAt.AddTicks(-1);
        (await AnswerAsync(author, 4, 2)).ShouldBeSuccess();

        (await ReadAnswerAsync(author)).Should().Be(
            new FeedbackAnswerDto(new SubjectReviewDto(4, null), new SubjectReviewDto(2, null), ClosesAt, CanChange: true));
        (await _fixture.ReadAnswersAsync(surveyed.Session.Id)).Should().ContainSingle().Which.EnrollmentId.Should().Be(author.Id);
        (await ReadEnrollmentAsync(author)).Feedback.Should().BeEquivalentTo(new { ClosesAt, Answered = true });
    }

    /// <summary>AC-ENR-75. The absent participant and the late answer are refused, and nothing is saved.</summary>
    [Fact]
    public async Task AnAbsentParticipantOrALateAnswer_IsRefusedWithoutASave()
    {
        var surveyed = await _fixture.ASurveyedSessionAsync(1, CompletedAt);

        _fixture.SignInAs(surveyed.Absent);
        (await ReadEnrollmentAsync(surveyed.Absent)).Feedback.Should().BeNull();
        (await AnswerAsync(surveyed.Absent, 5, 5)).ShouldContainError(FeedbackSurveyErrorCodes.NotInvited);

        _fixture.SignInAs(surveyed.Present[0]);
        _fixture.Now = ClosesAt;
        (await ReadEnrollmentAsync(surveyed.Present[0])).Feedback.Should().BeNull();
        (await AnswerAsync(surveyed.Present[0], 5, 5)).ShouldContainError(FeedbackSurveyErrorCodes.Closed);

        (await _fixture.ReadAnswersAsync(surveyed.Session.Id)).Should().BeEmpty();
    }

    /// <summary>AC-ENR-91. A rating off the scale and a comment of 1,001 characters are refused, whichever subject has them.</summary>
    [Fact]
    public async Task AnInvalidReview_IsRefusedWithoutASave()
    {
        var surveyed = await _fixture.ASurveyedSessionAsync(1, CompletedAt);
        var author = surveyed.Present[0];
        var longest = new string('a', 1000);
        _fixture.SignInAs(author);

        (await AnswerAsync(author, 0, 3)).ShouldContainError(FeedbackAnswerErrorCodes.InvalidRating);
        (await AnswerAsync(author, 5, 6)).ShouldContainError(FeedbackAnswerErrorCodes.InvalidRating);
        (await AnswerAsync(author, 5, 3, longest + "a")).ShouldContainError(FeedbackAnswerErrorCodes.CommentTooLong);
        (await _fixture.ReadAnswersAsync(surveyed.Session.Id)).Should().BeEmpty();

        (await AnswerAsync(author, 5, 3, longest)).ShouldBeSuccess();
        (await AnswerAsync(author, 6, 1)).ShouldContainError(FeedbackAnswerErrorCodes.InvalidRating);
        (await ReadAnswerAsync(author))!.Trainer.Should().Be(new SubjectReviewDto(5, longest));
    }

    /// <summary>
    /// AC-ENR-92. From the closing instant, the author still reads their answer and deletes it, and changes nothing.
    /// </summary>
    [Fact]
    public async Task OnceClosed_TheAnswerIsReadAndDeleted_ButNotChanged()
    {
        var surveyed = await _fixture.ASurveyedSessionAsync(1, CompletedAt);
        var author = surveyed.Present[0];
        _fixture.SignInAs(author);
        (await AnswerAsync(author, 5, 3, "Attentive.")).ShouldBeSuccess();

        _fixture.Now = ClosesAt;
        (await AnswerAsync(author, 1, 1)).ShouldContainError(FeedbackSurveyErrorCodes.Closed);
        (await ReadAnswerAsync(author)).Should().Be(
            new FeedbackAnswerDto(new SubjectReviewDto(5, "Attentive."), new SubjectReviewDto(3, null), ClosesAt, CanChange: false));
        (await ReadEnrollmentAsync(author)).Feedback.Should().BeEquivalentTo(new { ClosesAt, Answered = true });
        (await ReadAsync(surveyed.Session.Id.Value)).Should().Be(new SessionFeedbackDto { ClosesAt = ClosesAt, Trainer = 5m, Training = 3m });

        (await DeleteAsync(author)).ShouldBeSuccess();

        (await _fixture.ReadAnswersAsync(surveyed.Session.Id)).Should().BeEmpty();
        (await ReadEnrollmentAsync(author)).Feedback.Should().BeNull();
        (await ReadAsync(surveyed.Session.Id.Value)).Should().Be(new SessionFeedbackDto { ClosesAt = ClosesAt });
    }

    /// <summary>AC-ENR-75. After a break, one class attended is enough to answer, and none is not.</summary>
    [Fact]
    public async Task AfterABreak_OnlyWhoeverAttendedAClass_MayAnswer()
    {
        var surveyed = await _fixture.ASurveyedSessionAfterABreakAsync(CompletedAt.AddDays(14));
        _fixture.Now = CompletedAt.AddDays(14);

        _fixture.SignInAs(surveyed.Present[0]);
        (await ReadEnrollmentAsync(surveyed.Present[0])).Feedback!.Answered.Should().BeFalse();
        (await AnswerAsync(surveyed.Present[0], 5, 3)).ShouldBeSuccess();

        _fixture.SignInAs(surveyed.Absent);
        (await ReadEnrollmentAsync(surveyed.Absent)).Feedback.Should().BeNull();
        (await AnswerAsync(surveyed.Absent, 5, 5)).ShouldContainError(FeedbackSurveyErrorCodes.NotInvited);
        (await _fixture.ReadAnswersAsync(surveyed.Session.Id)).Should().ContainSingle()
            .Which.EnrollmentId.Should().Be(surveyed.Present[0].Id);
    }

    /// <summary>
    /// AC-ENR-93. A mark corrected to absent takes away neither the answer nor its change. Once the answer is deleted,
    /// it takes away the right to give another.
    /// </summary>
    [Fact]
    public async Task AMarkCorrectedToAbsent_LeavesTheAnswerAndItsChange()
    {
        var surveyed = await _fixture.ASurveyedSessionAsync(1, CompletedAt);
        var author = surveyed.Present[0];
        _fixture.SignInAs(author);
        (await AnswerAsync(author, 5, 3)).ShouldBeSuccess();

        (await CorrectToAbsentAsync(surveyed.Session.Occurrences.Single().Id.Value, author)).ShouldBeSuccess();

        (await AnswerAsync(author, 4, 2)).ShouldBeSuccess();
        (await ReadAnswerAsync(author))!.Trainer.Stars.Should().Be(4);
        (await DeleteAsync(author)).ShouldBeSuccess();
        (await AnswerAsync(author, 5, 5)).ShouldContainError(FeedbackSurveyErrorCodes.NotInvited);
    }

    /// <summary>
    /// AC-ENR-94. Somebody else's enrollment is not found, whether it is answered for, read or deleted, and its answer stays.
    /// </summary>
    [Fact]
    public async Task SomebodyElsesEnrollment_IsNotFound()
    {
        var surveyed = await _fixture.ASurveyedSessionAsync(1, CompletedAt);
        var author = surveyed.Present[0];
        _fixture.SignInAs(author);
        (await AnswerAsync(author, 5, 3)).ShouldBeSuccess();
        _fixture.SignInAsAnotherMember();

        (await AnswerAsync(author, 1, 1)).ShouldContainError(ErrorCodes.NotFound);
        (await ReadAnswerAsync(author)).Should().BeNull();
        (await DeleteAsync(author)).ShouldContainError(ErrorCodes.NotFound);

        (await _fixture.ReadAnswersAsync(surveyed.Session.Id)).Should().ContainSingle().Which.TrainerReview.Stars.Should().Be(5);
    }

    /// <summary>
    /// AC-ENR-76. A first answer, a change and a deletion that lose the race are a conflict, and nothing of them is kept.
    /// </summary>
    /// <param name="lost">What the save meets: the version of the row, or the index that allows one answer.</param>
    [Theory]
    [MemberData(nameof(LostRaces))]
    public async Task AnAnswerThatLosesTheRace_IsAConflict(Exception lost)
    {
        var surveyed = await _fixture.ASurveyedSessionAsync(1, CompletedAt);
        var author = surveyed.Present[0];
        _fixture.SignInAs(author);

        (await AnswerAsync(author, 5, 5, saveFails: lost)).ShouldContainError(ErrorCodes.ConcurrencyConflict);
        (await _fixture.ReadAnswersAsync(surveyed.Session.Id)).Should().BeEmpty();

        (await AnswerAsync(author, 5, 3)).ShouldBeSuccess();
        (await AnswerAsync(author, 1, 1, saveFails: lost)).ShouldContainError(ErrorCodes.ConcurrencyConflict);
        (await DeleteAsync(author, lost)).ShouldContainError(ErrorCodes.ConcurrencyConflict);
        (await ReadAnswerAsync(author))!.Trainer.Stars.Should().Be(5);
    }

    /// <summary>
    /// AC-ENR-78. The trainer reads no average until somebody answers, then the averages of every answer at once, the
    /// survey still open.
    /// </summary>
    [Fact]
    public async Task ASecondAnswer_MovesTheAverages_WhileTheSurveyIsOpen()
    {
        var surveyed = await _fixture.ASurveyedSessionAsync(2, CompletedAt);
        (await ReadAsync(surveyed.Session.Id.Value)).Should().Be(new SessionFeedbackDto { ClosesAt = ClosesAt });

        _fixture.SignInAs(surveyed.Present[0]);
        (await AnswerAsync(surveyed.Present[0], 5, 3)).ShouldBeSuccess();
        (await ReadAsync(surveyed.Session.Id.Value)).Should().Be(new SessionFeedbackDto { ClosesAt = ClosesAt, Trainer = 5m, Training = 3m });

        _fixture.SignInAs(surveyed.Present[1]);
        (await AnswerAsync(surveyed.Present[1], 4, 4)).ShouldBeSuccess();
        (await ReadAsync(surveyed.Session.Id.Value)).Should().Be(new SessionFeedbackDto { ClosesAt = ClosesAt, Trainer = 4.5m, Training = 3.5m });
    }

    /// <summary>
    /// ENR-112. A deleted answer leaves the averages, cannot be deleted twice, and may be given again while the survey is
    /// open.
    /// </summary>
    [Fact]
    public async Task ADeletedAnswer_LeavesTheAverages_AndMayBeGivenAgainWhileOpen()
    {
        var surveyed = await _fixture.ASurveyedSessionAsync(2, CompletedAt);
        foreach (var (enrollment, stars) in surveyed.Present.Zip([1, 4]))
        {
            _fixture.SignInAs(enrollment);
            (await AnswerAsync(enrollment, stars, stars)).ShouldBeSuccess();
        }

        _fixture.SignInAs(surveyed.Present[0]);
        (await DeleteAsync(surveyed.Present[0])).ShouldBeSuccess();
        (await DeleteAsync(surveyed.Present[0])).ShouldContainError(ErrorCodes.NotFound);

        (await ReadAnswerAsync(surveyed.Present[0])).Should().BeNull();
        (await ReadEnrollmentAsync(surveyed.Present[0])).Feedback!.Answered.Should().BeFalse();
        (await ReadAsync(surveyed.Session.Id.Value)).Should().Be(new SessionFeedbackDto { ClosesAt = ClosesAt, Trainer = 4m, Training = 4m });
        (await AnswerAsync(surveyed.Present[0], 5, 3)).ShouldBeSuccess();
        (await ReadAsync(surveyed.Session.Id.Value)).Should().Be(new SessionFeedbackDto { ClosesAt = ClosesAt, Trainer = 4.5m, Training = 3.5m });
    }

    /// <summary>
    /// ENR-120. The author of a removed answer reads that it was removed, has nothing left to read, change or delete, and
    /// gives no other one for that session. The averages forget its stars.
    /// </summary>
    [Fact]
    public async Task TheAuthorOfARemovedAnswer_CanNeitherDeleteNorReplaceIt()
    {
        var surveyed = await _fixture.ASurveyedSessionAsync(2, CompletedAt);
        var (author, other) = (surveyed.Present[0], surveyed.Present[1]);
        _fixture.SignInAs(other);
        (await AnswerAsync(other, 5, 5)).ShouldBeSuccess();
        _fixture.SignInAs(author);
        (await AnswerAsync(author, 1, 3, "Idiot.")).ShouldBeSuccess();
        (await ReadEnrollmentAsync(author)).Feedback.Should().BeEquivalentTo(new { Answered = true, Removed = false, CanComment = true, SuspendedUntil = (DateTimeOffset?)null });

        await _fixture.RemoveAnswerAsync(author);

        (await ReadEnrollmentAsync(author)).Feedback.Should().BeEquivalentTo(new { Answered = true, Removed = true, CanComment = true, SuspendedUntil = (DateTimeOffset?)null });
        (await ReadAnswerAsync(author)).Should().BeNull();
        (await DeleteAsync(author)).ShouldContainError(ErrorCodes.NotFound);
        (await AnswerAsync(author, 5, 5)).ShouldContainError(FeedbackAnswerErrorCodes.Removed);
        (await ReadAsync(surveyed.Session.Id.Value)).Should().Be(new SessionFeedbackDto { ClosesAt = ClosesAt, Trainer = 5m, Training = 5m });
    }

    /// <summary>
    /// AC-ENR-100 and AC-ENR-122. Two warnings change nothing for the next session. From the third on, the member gives no
    /// answer, not even stars alone, and reads until when. At that exact instant the stars are recorded.
    /// </summary>
    [Fact]
    public async Task TheThirdWarning_SuspendsStarsAndComments_UntilItsExactEnd()
    {
        var member = UserId.Generate();
        for (var day = 0; day < 3; day++)
        {
            _fixture.Now = CompletedAt.AddDays(day);
            var warned = (await _fixture.ASurveyedSessionAsync(1, _fixture.Now, member)).Present[0];
            _fixture.SignInAs(warned);
            (await ReadRightAsync()).Should().BeEquivalentTo(new { CanAnswer = true, SuspendedUntil = (DateTimeOffset?)null });
            (await AnswerAsync(warned, 1, 3, "Idiot.")).ShouldBeSuccess();
            await _fixture.RemoveAnswerAsync(warned);
        }

        var end = CompletedAt.AddDays(2 + 90);
        (await ReadRightAsync()).Should().BeEquivalentTo(new FeedbackRightDto(false, end,
        [
            .. Enumerable.Range(0, 3).Select(day => new ActiveWarningDto(
                CompletedAt.AddDays(day), CompletedAt.AddDays(day + 90), "Insulting"))
        ]), options => options.WithStrictOrdering());

        var next = await _fixture.ASurveyedSessionAsync(1, end.AddDays(-5), member);
        _fixture.Now = end.AddSeconds(-1);
        (await ReadRightAsync()).Should().BeEquivalentTo(new { CanAnswer = false, SuspendedUntil = end });
        (await ReadRightAsync()).ActiveWarnings.Should().ContainSingle("the first two have ended meanwhile");
        (await ReadEnrollmentAsync(next.Present[0])).Feedback.Should().BeEquivalentTo(new { Answered = false, Removed = false, CanComment = false, SuspendedUntil = end });
        (await AnswerAsync(next.Present[0], 5, 3)).ShouldContainError(FeedbackAnswerErrorCodes.Suspended);
        (await _fixture.ReadAnswersAsync(next.Session.Id)).Should().BeEmpty();

        _fixture.Now = end;
        (await ReadRightAsync()).Should().BeEquivalentTo(new FeedbackRightDto(true, null, []));
        (await AnswerAsync(next.Present[0], 5, 3)).ShouldBeSuccess();
        (await ReadAnswerAsync(next.Present[0]))!.Trainer.Should().Be(new SubjectReviewDto(5, null));
    }

    /// <summary>
    /// AC-ENR-123. During a suspension an earlier answer stays as it is, whatever its author sends. They read it and may
    /// delete it. Nobody else reads anything of their situation.
    /// </summary>
    [Fact]
    public async Task ASuspendedMember_DeletesAnEarlierAnswer_AndChangesNothing()
    {
        var surveyed = await _fixture.ASurveyedSessionAsync(1, CompletedAt);
        var author = surveyed.Present[0];
        _fixture.SignInAs(author);
        (await AnswerAsync(author, 4, 3, "Too fast.")).ShouldBeSuccess();
        await _fixture.WarnAsync(author.Participant, CompletedAt, CompletedAt, CompletedAt);

        (await AnswerAsync(author, 5, 3, "Too fast.")).ShouldContainError(FeedbackAnswerErrorCodes.Suspended);
        (await AnswerAsync(author, 4, 3)).ShouldContainError(FeedbackAnswerErrorCodes.Suspended);

        (await ReadAnswerAsync(author))!.Trainer.Should().Be(new SubjectReviewDto(4, "Too fast."));
        (await DeleteAsync(author)).ShouldBeSuccess();
        (await _fixture.ReadAnswersAsync(surveyed.Session.Id)).Should().BeEmpty();
        _fixture.SignInAsAnotherMember();
        (await ReadRightAsync()).Should().BeEquivalentTo(new FeedbackRightDto(true, null, []));
    }

    /// <summary>Another trainer finds no survey, and neither does the trainer of a session that never had one.</summary>
    [Fact]
    public async Task AnotherTrainerOrASessionWithoutASurvey_FindsNothing()
    {
        var surveyed = await _fixture.ASurveyedSessionAsync(1, CompletedAt);
        _fixture.SignInAsAnotherTrainer();

        (await ReadAsync(surveyed.Session.Id.Value)).Should().BeNull();
        _fixture.Now = Moments.Now;
        (await ReadAsync(await ASessionWithoutASurveyAsync())).Should().BeNull();
    }

    /// <summary>
    /// The administration pages every survey, the latest to close first, each with the title the catalog states and the
    /// averages of its own answers.
    /// </summary>
    [Fact]
    public async Task TheAdministration_PagesEverySurvey_TheLatestToCloseFirst()
    {
        var earlier = await _fixture.ASurveyedSessionAsync(2, CompletedAt);
        foreach (var (enrollment, stars) in earlier.Present.Zip([5, 4]))
        {
            _fixture.SignInAs(enrollment);
            (await AnswerAsync(enrollment, stars, 3)).ShouldBeSuccess();
        }

        _fixture.SignInAsAnotherTrainer();
        var later = await _fixture.ASurveyedSessionAsync(1, CompletedAt.AddDays(1));
        _fixture.NameTraining(later.Session.TrainingId.Value, "Event storming");

        var first = await PageAsync(1);
        var second = await PageAsync(2);

        first.TotalCount.Should().Be(2);
        first.Items.Should().ContainSingle().Which.Should().BeEquivalentTo(new SurveyedSessionDto
        {
            TrainingSessionId = later.Session.Id.Value,
            TrainingId = later.Session.TrainingId.Value,
            TrainingTitle = "Event storming",
            StartsAt = later.Session.Occurrences.Single().Schedule.StartsAt,
            EndsAt = later.Session.Occurrences.Single().Schedule.EndsAt,
            Feedback = new SessionFeedbackDto { ClosesAt = ClosesAt.AddDays(1) }
        });
        var answered = second.Items.Should().ContainSingle().Which;
        answered.TrainingSessionId.Should().Be(earlier.Session.Id.Value);
        answered.TrainingTitle.Should().BeNull();
        answered.Feedback.Should().Be(new SessionFeedbackDto { ClosesAt = ClosesAt, Trainer = 4.5m, Training = 3m });
    }

    /// <summary>An empty identifier is refused before the handlers run, and what a review holds is left to the domain.</summary>
    [Fact]
    public void EmptyIdentifiers_AreRefusedByTheValidators()
    {
        var offScale = new FeedbackRequest(new SubjectReviewRequest(0, null), new SubjectReviewRequest(6, null));

        new GiveFeedbackCommandValidator().Validate(new GiveFeedbackCommand { EnrollmentId = Guid.Empty, Reviews = offScale })
            .IsValid.Should().BeFalse();
        new GiveFeedbackCommandValidator().Validate(new GiveFeedbackCommand { EnrollmentId = Guid.NewGuid(), Reviews = offScale })
            .IsValid.Should().BeTrue();
        new DeleteFeedbackCommandValidator().Validate(new DeleteFeedbackCommand(Guid.Empty)).IsValid.Should().BeFalse();
        new DeleteFeedbackCommandValidator().Validate(new DeleteFeedbackCommand(Guid.NewGuid())).IsValid.Should().BeTrue();
        new GetFeedbackAnswerByEnrollmentIdQueryValidator().Validate(new GetFeedbackAnswerByEnrollmentIdQuery(Guid.Empty))
            .IsValid.Should().BeFalse();
        new GetFeedbackByTrainingSessionIdQueryValidator().Validate(new GetFeedbackByTrainingSessionIdQuery(Guid.Empty))
            .IsValid.Should().BeFalse();
    }

    private Task<Result> AnswerAsync(
        Enrollment enrollment, int trainerStars, int trainingStars, string? onTheTrainer = null, Exception? saveFails = null)
        => _fixture.SendAsync(new GiveFeedbackCommand
        {
            EnrollmentId = enrollment.Id.Value,
            Reviews = new FeedbackRequest(new SubjectReviewRequest(trainerStars, onTheTrainer), new SubjectReviewRequest(trainingStars, null))
        }, saveFails);

    private Task<Result> DeleteAsync(Enrollment enrollment, Exception? saveFails = null)
        => _fixture.SendAsync(new DeleteFeedbackCommand(enrollment.Id.Value), saveFails);

    private Task<FeedbackAnswerDto?> ReadAnswerAsync(Enrollment enrollment) => _fixture.GetFeedbackAnswerAsync(enrollment.Id.Value);

    private Task<FeedbackRightDto> ReadRightAsync() => _fixture.GetFeedbackRightAsync();

    private Task<Result> CorrectToAbsentAsync(Guid occurrenceId, Enrollment enrollment)
        => _fixture.SendAsync(new CorrectAttendanceMarkCommand
        {
            TrainingOccurrenceId = occurrenceId,
            EnrollmentId = enrollment.Id.Value,
            ExpectedMark = "Present",
            Mark = "Absent",
            Reason = "Signed register"
        });

    // The list and the detail say the same thing of the same enrollment.
    private async Task<EnrollmentDto> ReadEnrollmentAsync(Enrollment enrollment)
    {
        var detail = (await _fixture.GetEnrollmentAsync(enrollment.Id.Value))!;
        (await _fixture.GetMemberEnrollmentsAsync()).Items.Single(item => item.Id == enrollment.Id.Value).Feedback.Should().Be(detail.Feedback);
        return detail;
    }

    private Task<SessionFeedbackDto?> ReadAsync(Guid trainingSessionId) => _fixture.GetFeedbackAsync(trainingSessionId);

    private async Task<Guid> ASessionWithoutASurveyAsync() => await _fixture.APublishedSessionAsync();

    private Task<PagedResult<SurveyedSessionDto>> PageAsync(int page) => _fixture.GetSurveyedSessionsAsync(new PageRequest { Page = page, PageSize = 1 });
}
