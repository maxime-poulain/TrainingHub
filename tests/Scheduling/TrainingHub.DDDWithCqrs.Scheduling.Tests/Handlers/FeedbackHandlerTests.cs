using AwesomeAssertions;
using TrainingHub.DDDWithCqrs.Scheduling.Application.Features.FeedbackSurveys.Answer;
using TrainingHub.DDDWithCqrs.Scheduling.Application.Features.FeedbackSurveys.GetByTrainingSessionId;
using TrainingHub.DDDWithCqrs.Scheduling.Tests.Helpers;
using TrainingHub.Shared.Common;
using TrainingHub.Shared.Common.Errors;
using TrainingHub.Shared.Common.Pagination;
using TrainingHub.Shared.Common.Results;
using TrainingHub.Shared.Scheduling.Application.Changes;
using TrainingHub.Shared.Scheduling.Application.Dtos.Enrollments;
using TrainingHub.Shared.Scheduling.Application.Dtos.Feedback;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.EnrollmentAggregate;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.FeedbackSurveyAggregate;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.FeedbackSurveyAggregate.ValueObjects;
using TrainingHub.Shared.Scheduling.Domain.Tests.Helpers;
using Xunit;

namespace TrainingHub.DDDWithCqrs.Scheduling.Tests.Handlers;

/// <summary>
/// The survey of a completed session through the commands and queries: one anonymous answer per invited enrollment, and
/// averages for its trainer and the administration (ADR 0204).
/// </summary>
public sealed class FeedbackHandlerTests : IAsyncLifetime
{
    private static readonly DateTimeOffset CompletedAt = Moments.Now.AddDays(31);
    private static readonly DateTimeOffset ClosesAt = CompletedAt.AddDays(14);
    private TrainingSessionCommandTestFixture _fixture = null!;

    /// <summary>Builds the database this test runs against.</summary>
    public async Task InitializeAsync()
    {
        _fixture = await TrainingSessionCommandTestFixture.CreateAsync();
        _fixture.Now = CompletedAt;
    }

    /// <summary>Closes the connection, and the database with it.</summary>
    public async Task DisposeAsync() => await _fixture.DisposeAsync();

    /// <summary>AC-ENR-76. A present participant answers once, and their second answer is refused.</summary>
    [Fact]
    public async Task APresentParticipant_AnswersOnce()
    {
        var surveyed = await _fixture.ASurveyedSessionAsync(1, CompletedAt);
        _fixture.SignInAs(surveyed.Present[0]);
        (await ReadEnrollmentAsync(surveyed.Present[0])).Feedback!.Answered.Should().BeFalse();

        (await AnswerAsync(surveyed.Present[0], 5, 4, 3, 2)).ShouldBeSuccess();
        (await AnswerAsync(surveyed.Present[0], 1, 1, 1, 1)).ShouldContainError(FeedbackSurveyErrorCodes.AlreadyAnswered);

        var survey = (await _fixture.ReadSurveyAsync(surveyed.Session.Id))!;
        survey.Receipts.Enrollments.Should().Equal(surveyed.Present[0].Id);
        survey.Tally.Should().Be(FeedbackTally.Empty.With(Surveys.Answer(5, 4, 3, 2)));
        (await ReadEnrollmentAsync(surveyed.Present[0])).Feedback.Should().BeEquivalentTo(new { ClosesAt, Answered = true });
    }

    /// <summary>AC-ENR-75. The absent participant and the late answer are refused, and neither changes the survey.</summary>
    [Fact]
    public async Task AnAbsentParticipantOrALateAnswer_IsRefusedWithoutASave()
    {
        var surveyed = await _fixture.ASurveyedSessionAsync(1, CompletedAt);

        _fixture.SignInAs(surveyed.Absent);
        (await ReadEnrollmentAsync(surveyed.Absent)).Feedback.Should().BeNull();
        (await AnswerAsync(surveyed.Absent, 5, 5, 5, 5)).ShouldContainError(FeedbackSurveyErrorCodes.NotInvited);

        _fixture.SignInAs(surveyed.Present[0]);
        (await AnswerAsync(surveyed.Present[0], 5, 5, 5, 6)).ShouldContainError(FeedbackSurveyErrorCodes.InvalidRating);
        _fixture.Now = ClosesAt;
        (await ReadEnrollmentAsync(surveyed.Present[0])).Feedback.Should().BeNull();
        (await AnswerAsync(surveyed.Present[0], 5, 5, 5, 5)).ShouldContainError(FeedbackSurveyErrorCodes.Closed);

        (await _fixture.ReadSurveyAsync(surveyed.Session.Id))!.Tally.Should().Be(FeedbackTally.Empty);
    }

    /// <summary>AC-ENR-75. After a break, one class attended is enough to answer, and none is not.</summary>
    [Fact]
    public async Task AfterABreak_OnlyWhoeverAttendedAClass_MayAnswer()
    {
        var surveyed = await _fixture.ASurveyedSessionAfterABreakAsync(CompletedAt.AddDays(14));
        _fixture.Now = CompletedAt.AddDays(14);

        _fixture.SignInAs(surveyed.Present[0]);
        (await ReadEnrollmentAsync(surveyed.Present[0])).Feedback!.Answered.Should().BeFalse();
        (await AnswerAsync(surveyed.Present[0], 5, 4, 3, 2)).ShouldBeSuccess();

        _fixture.SignInAs(surveyed.Absent);
        (await ReadEnrollmentAsync(surveyed.Absent)).Feedback.Should().BeNull();
        (await AnswerAsync(surveyed.Absent, 5, 5, 5, 5)).ShouldContainError(FeedbackSurveyErrorCodes.NotInvited);
        (await _fixture.ReadSurveyAsync(surveyed.Session.Id))!.Receipts.Enrollments.Should().Equal(surveyed.Present[0].Id);
    }

    /// <summary>Somebody else's enrollment is not found, whether or not it has a survey.</summary>
    [Fact]
    public async Task SomebodyElsesEnrollment_IsNotFound()
    {
        var surveyed = await _fixture.ASurveyedSessionAsync(1, CompletedAt);
        _fixture.SignInAsAnotherMember();

        (await AnswerAsync(surveyed.Present[0], 5, 5, 5, 5)).ShouldContainError(ErrorCodes.NotFound);

        (await _fixture.ReadSurveyAsync(surveyed.Session.Id))!.Receipts.Enrollments.Should().BeEmpty();
    }

    /// <summary>AC-ENR-76. An answer that loses the race is a conflict, and nothing of it is kept.</summary>
    [Fact]
    public async Task AnAnswerThatLosesTheRace_IsAConflict()
    {
        var surveyed = await _fixture.ASurveyedSessionAsync(1, CompletedAt);
        _fixture.SignInAs(surveyed.Present[0]);

        (await AnswerAsync(surveyed.Present[0], 5, 5, 5, 5, new ConcurrencyConflictException("lost", new InvalidOperationException())))
            .ShouldContainError(ErrorCodes.ConcurrencyConflict);

        (await _fixture.ReadSurveyAsync(surveyed.Session.Id))!.Tally.Should().Be(FeedbackTally.Empty);
    }

    /// <summary>AC-ENR-78. The trainer reads nothing before the closing, then averages from five answers and not from four.</summary>
    [Theory]
    [InlineData(4, SessionFeedbackDto.TooFewAnswers)]
    [InlineData(5, SessionFeedbackDto.Available)]
    public async Task TheTrainer_ReadsAveragesOnceClosedAndFromFiveAnswers(int answers, string expected)
    {
        var surveyed = await _fixture.ASurveyedSessionAsync(5, CompletedAt);
        foreach (var enrollment in surveyed.Present.Take(answers))
        {
            _fixture.SignInAs(enrollment);
            (await AnswerAsync(enrollment, 5, 4, 3, 2)).ShouldBeSuccess();
        }

        _fixture.Now = ClosesAt.AddTicks(-1);
        (await ReadAsync(surveyed.Session.Id.Value)).Should().BeEquivalentTo(
            new SessionFeedbackDto { Availability = SessionFeedbackDto.Open, ClosesAt = ClosesAt });
        _fixture.Now = ClosesAt;
        var available = expected == SessionFeedbackDto.Available;
        (await ReadAsync(surveyed.Session.Id.Value)).Should().BeEquivalentTo(new SessionFeedbackDto
        {
            Availability = expected,
            ClosesAt = ClosesAt,
            Content = available ? 5m : null,
            Trainer = available ? 4m : null,
            Organization = available ? 3m : null,
            Recommendation = available ? 2m : null
        });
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

    /// <summary>The administration pages every survey, the latest to close first, with the title the catalog states.</summary>
    [Fact]
    public async Task TheAdministration_PagesEverySurvey_TheLatestToCloseFirst()
    {
        var earlier = await _fixture.ASurveyedSessionAsync(1, CompletedAt);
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
            Feedback = new SessionFeedbackDto { Availability = SessionFeedbackDto.Open, ClosesAt = ClosesAt.AddDays(1) }
        });
        second.Items.Should().ContainSingle().Which.Should().Match<SurveyedSessionDto>(session =>
            session.TrainingSessionId == earlier.Session.Id.Value && session.TrainingTitle == null);
    }

    /// <summary>An empty identifier is refused before the handlers run.</summary>
    [Fact]
    public void EmptyIdentifiers_AreRefusedByTheValidators()
    {
        var ratings = new FeedbackRequest(5, 5, 5, 5);

        new GiveFeedbackCommandValidator().Validate(new GiveFeedbackCommand { EnrollmentId = Guid.Empty, Ratings = ratings })
            .IsValid.Should().BeFalse();
        new GiveFeedbackCommandValidator().Validate(new GiveFeedbackCommand { EnrollmentId = Guid.NewGuid(), Ratings = ratings })
            .IsValid.Should().BeTrue();
        new GetFeedbackByTrainingSessionIdQueryValidator().Validate(new GetFeedbackByTrainingSessionIdQuery(Guid.Empty))
            .IsValid.Should().BeFalse();
    }

    private Task<Result> AnswerAsync(
        Enrollment enrollment, int content, int trainer, int organization, int recommendation, Exception? saveFails = null)
        => _fixture.SendAsync(new GiveFeedbackCommand
        {
            EnrollmentId = enrollment.Id.Value,
            Ratings = new FeedbackRequest(content, trainer, organization, recommendation)
        }, saveFails);

    // The list and the detail say the same thing of the same enrollment.
    private async Task<EnrollmentDto> ReadEnrollmentAsync(Enrollment enrollment)
    {
        var detail = (await _fixture.GetEnrollmentAsync(enrollment.Id.Value))!;
        (await _fixture.GetMemberEnrollmentsAsync()).Items.Single().Feedback.Should().Be(detail.Feedback);
        return detail;
    }

    private Task<SessionFeedbackDto?> ReadAsync(Guid trainingSessionId) => _fixture.GetFeedbackAsync(trainingSessionId);

    private async Task<Guid> ASessionWithoutASurveyAsync() => await _fixture.APublishedSessionAsync();

    private Task<PagedResult<SurveyedSessionDto>> PageAsync(int page) => _fixture.GetSurveyedSessionsAsync(new PageRequest { Page = page, PageSize = 1 });
}
