using AwesomeAssertions;
using TrainingHub.DDD.Scheduling.Application.Tests.Helpers;
using TrainingHub.Shared.Common.Pagination;
using TrainingHub.Shared.Scheduling.Application.Dtos.Feedback;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.FeedbackAnswerAggregate;
using TrainingHub.Shared.Scheduling.Domain.Tests.Helpers;
using TrainingHub.Shared.Scheduling.Infrastructure.Tests.Helpers;
using Xunit;

namespace TrainingHub.DDD.Scheduling.Application.Tests.Services.ReviewServices;

/// <summary>
/// The public reviews of a training and of a trainer, read through the application service (ADR 0223).
/// </summary>
public sealed class ReviewApplicationServiceTests : IAsyncLifetime
{
    private static readonly DateTimeOffset CompletedAt = Moments.Now.AddDays(31);
    private TrainingSessionServiceTestFixture _fixture = null!;

    /// <summary>Builds the database this test runs against.</summary>
    public async Task InitializeAsync()
    {
        _fixture = await TrainingSessionServiceTestFixture.CreateAsync();
        _fixture.Now = CompletedAt;
    }

    /// <summary>Closes the connection, and the database with it.</summary>
    public async Task DisposeAsync() => await _fixture.DisposeAsync();

    /// <summary>
    /// AC-ENR-110, AC-ENR-111 and AC-ENR-119. One answer is published at once, on the training's page and on the trainer's,
    /// each with its own stars, its own comment and the identifier of that comment, and with nothing else.
    /// </summary>
    [Fact]
    public async Task ASingleAnswer_IsReadAtOnce_OnBothPages()
    {
        var surveyed = await ASurveyedSessionAsync(1);
        var answer = await _fixture.AnAnswerAsync(surveyed, surveyed.Present[0], "Attentive.", "Well paced.");

        (await ReadTrainingAsync(surveyed)).Should().BeEquivalentTo(new PublicReviewsDto(
            new PublicRatingDto(3m, "FewerThanFive"), Page([(answer.TrainingCommentId, "Well paced.")], total: 1)));
        (await ReadTrainerAsync()).Should().BeEquivalentTo(new PublicReviewsDto(
            new PublicRatingDto(5m, "FewerThanFive"), Page([(answer.TrainerCommentId, "Attentive.")], total: 1)));
    }

    /// <summary>AC-ENR-112. A page without a single answer has no rating, and an empty page of comments.</summary>
    [Fact]
    public async Task WithoutAnAnswer_ThereIsNoRating()
    {
        var surveyed = await ASurveyedSessionAsync(1);

        (await ReadTrainingAsync(surveyed)).Should().BeEquivalentTo(new PublicReviewsDto(null, Page([], total: 0)));
        (await ReadTrainerAsync()).Should().BeEquivalentTo(new PublicReviewsDto(null, Page([], total: 0)));
    }

    /// <summary>AC-ENR-113 and AC-ENR-116. The page asked for is cut from every comment, and the range moves at five ratings.</summary>
    [Fact]
    public async Task TheSecondPage_HoldsTheOldestComments()
    {
        var surveyed = await ASurveyedSessionAsync(5);
        var answers = new List<FeedbackAnswer>();
        foreach (var (enrollment, rank) in surveyed.Present.Zip(Enumerable.Range(1, 5)))
        {
            answers.Add(await _fixture.AnAnswerAsync(surveyed, enrollment, $"Trainer {rank}", $"Training {rank}"));
        }

        var paging = new PageRequest { Page = 2, PageSize = 3 };

        (await ReadTrainingAsync(surveyed, paging)).Should().BeEquivalentTo(
            new PublicReviewsDto(new PublicRatingDto(3m, "FiveOrMore"), Page([(answers[1].TrainingCommentId, "Training 2"), (answers[0].TrainingCommentId, "Training 1")], total: 5, paging)),
            options => options.WithStrictOrdering());
        (await ReadTrainerAsync(paging)).Should().BeEquivalentTo(
            new PublicReviewsDto(new PublicRatingDto(5m, "FiveOrMore"), Page([(answers[1].TrainerCommentId, "Trainer 2"), (answers[0].TrainerCommentId, "Trainer 1")], total: 5, paging)),
            options => options.WithStrictOrdering());
    }

    /// <summary>
    /// AC-ENR-114. Once a training leaves the catalog its reviews are not found, and once a trainer has no public page
    /// neither are theirs. An unknown one answers the same.
    /// </summary>
    [Fact]
    public async Task WithoutItsPublicPage_NothingIsFound()
    {
        var surveyed = await ASurveyedSessionAsync(1);
        await _fixture.AnAnswerAsync(surveyed, surveyed.Present[0], "Attentive.", "Well paced.");

        _fixture.WithholdTraining(surveyed.Session.TrainingId.Value);
        (await ReadTrainingAsync(surveyed)).Should().BeNull();
        (await ReadTrainerAsync()).Should().NotBeNull("the trainer has other trainings on offer");

        _fixture.TakeDownThePageOf(_fixture.Caller);
        (await ReadTrainerAsync()).Should().BeNull();
        (await ReadUnknownTrainingAsync()).Should().BeNull();
    }

    private static PagedResult<PublicCommentDto> Page((FeedbackCommentId Id, string Text)[] comments, int total, PageRequest? paging = null)
    {
        var asked = paging ?? new PageRequest();
        return new PagedResult<PublicCommentDto>(
            [.. comments.Select(comment => new PublicCommentDto(comment.Id.Value, comment.Text))], asked.Page, asked.PageSize, total);
    }

    private async Task<SurveyedSession> ASurveyedSessionAsync(int present)
    {
        var surveyed = await _fixture.ASurveyedSessionAsync(present, CompletedAt);
        _fixture.NameTraining(surveyed.Session.TrainingId.Value, "Event storming, hands on");
        return surveyed;
    }

    private Task<PublicReviewsDto?> ReadTrainingAsync(SurveyedSession surveyed, PageRequest? paging = null)
        => _fixture.RunReviewsAsync(service => service.GetByTrainingAsync(surveyed.Session.TrainingId.Value, paging ?? new PageRequest()));

    private Task<PublicReviewsDto?> ReadTrainerAsync(PageRequest? paging = null)
        => _fixture.RunReviewsAsync(service => service.GetByTrainerAsync(_fixture.Caller.Value, paging ?? new PageRequest()));

    private Task<PublicReviewsDto?> ReadUnknownTrainingAsync()
        => _fixture.RunReviewsAsync(service => service.GetByTrainingAsync(Guid.NewGuid(), new PageRequest()));
}
