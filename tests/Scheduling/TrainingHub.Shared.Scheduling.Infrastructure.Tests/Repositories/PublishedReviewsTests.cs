using AwesomeAssertions;
using TrainingHub.Shared.Common.Pagination;
using TrainingHub.Shared.Scheduling.Domain;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.FeedbackAnswerAggregate.ValueObjects;
using TrainingHub.Shared.Scheduling.Domain.Tests.Helpers;
using TrainingHub.Shared.Scheduling.Infrastructure.Repositories;
using TrainingHub.Shared.Scheduling.Infrastructure.Tests.Helpers;
using Xunit;

namespace TrainingHub.Shared.Scheduling.Infrastructure.Tests.Repositories;

/// <summary>
/// Which ratings and comments belong to a training and to a trainer in public, and in which order, read from a database
/// through the definition both stacks share (ADR 0223).
/// </summary>
public sealed class PublishedReviewsTests : IAsyncLifetime
{
    private static readonly DateTimeOffset CompletedAt = Moments.Now.AddDays(31);
    private readonly TrainerId _trainer = TrainerId.Generate();
    private readonly TrainingId _training = TrainingId.Generate();
    private SchedulingStore _store = null!;

    /// <summary>Builds the database this test runs against.</summary>
    public async Task InitializeAsync() => _store = await SchedulingStore.CreateAsync();

    /// <summary>Closes the connection, and the database with it.</summary>
    public async Task DisposeAsync() => await _store.DisposeAsync();

    /// <summary>
    /// AC-ENR-115. A training keeps the ratings it received under its former trainer and adds those of the next one, and
    /// each trainer keeps their own. Another training of the same trainer counts for the trainer alone.
    /// </summary>
    [Fact]
    public async Task Ratings_FollowTheTrainingAndTheTrainerOfTheirSession()
    {
        var successor = TrainerId.Generate();
        await RatedAsync(_trainer, _training, trainerStars: 5, trainingStars: 4);
        await RatedAsync(successor, _training, trainerStars: 2, trainingStars: 1);
        await RatedAsync(_trainer, TrainingId.Generate(), trainerStars: 4, trainingStars: 5);

        await using var context = _store.OpenSession();
        var answers = new FeedbackAnswerRepository(context);

        (await answers.GetTrainingRatingAsync(_training)).Should().Be(Rating(2, 5));
        (await answers.GetTrainerRatingAsync(_trainer)).Should().Be(Rating(2, 9));
        (await answers.GetTrainerRatingAsync(successor)).Should().Be(Rating(1, 2));
    }

    /// <summary>AC-ENR-112. Nobody having rated is no rating rather than zero, and an empty page.</summary>
    [Fact]
    public async Task WithoutAnAnswer_ThereIsNoRatingAndNoComment()
    {
        await PublishedSessions.SurveyedAsync(_store, _trainer, 1, CompletedAt, training: _training);

        await using var context = _store.OpenSession();
        var answers = new FeedbackAnswerRepository(context);

        (await answers.GetTrainingRatingAsync(_training)).Should().BeNull();
        (await answers.GetTrainerRatingAsync(_trainer)).Should().BeNull();
        (await answers.GetTrainingCommentsPageAsync(_training, new PageRequest())).TotalCount.Should().Be(0);
        (await answers.GetTrainerCommentsPageAsync(_trainer, new PageRequest())).Items.Should().BeEmpty();
    }

    /// <summary>
    /// AC-ENR-116 and AC-ENR-119. Twelve comments given across two sessions are read five at a time, the latest first. An
    /// answer without a comment on the subject has no place among them, and the other subject's comments stay out.
    /// </summary>
    [Fact]
    public async Task Comments_ArePagedLatestFirst_WithoutTheAnswersThatHaveNone()
    {
        var number = 0;
        foreach (var _ in Enumerable.Range(0, 2))
        {
            var surveyed = await PublishedSessions.SurveyedAsync(_store, _trainer, 7, CompletedAt, training: _training);
            foreach (var enrollment in surveyed.Present)
            {
                var comments = ++number is 3 or 9 ? (null, null) : ($"Trainer {number}", $"Training {number}");
                await PublishedSessions.AnswerAsync(
                    _store, surveyed, enrollment, CompletedAt, comments.Item1, trainingComment: comments.Item2);
            }
        }

        int[] latestFirst = [14, 13, 12, 11, 10, 8, 7, 6, 5, 4, 2, 1];
        await using var context = _store.OpenSession();
        var answers = new FeedbackAnswerRepository(context);

        foreach (var page in new[] { 1, 2, 3 })
        {
            var paging = new PageRequest { Page = page, PageSize = 5 };
            var expected = latestFirst.Skip((page - 1) * 5).Take(5).ToArray();

            var onTheTrainer = await answers.GetTrainerCommentsPageAsync(_trainer, paging);
            var onTheTraining = await answers.GetTrainingCommentsPageAsync(_training, paging);

            onTheTrainer.Items.Select(answer => answer.TrainerReview.Comment).Should().Equal(expected.Select(rank => $"Trainer {rank}"));
            onTheTraining.Items.Select(answer => answer.TrainingReview.Comment).Should().Equal(expected.Select(rank => $"Training {rank}"));
            (onTheTrainer.TotalCount, onTheTraining.TotalCount).Should().Be((12, 12));
        }

        (await answers.GetTrainerRatingAsync(_trainer)).Should().Be(Rating(14, 70), "a rating counts with or without a comment");
    }

    /// <summary>
    /// AC-ENR-118. A changed comment is read at once and keeps its place, even with other comments given since. A comment
    /// taken back leaves the page, and its stars still count.
    /// </summary>
    [Fact]
    public async Task AChangedComment_KeepsItsPlace_AndACommentTakenBackLeavesItsStars()
    {
        var surveyed = await PublishedSessions.SurveyedAsync(_store, _trainer, 3, CompletedAt, training: _training);
        foreach (var (enrollment, comment) in surveyed.Present.Zip(["First.", "Second.", "Third."]))
        {
            await PublishedSessions.AnswerAsync(_store, surveyed, enrollment, CompletedAt, comment);
        }

        await ChangeAsync(surveyed, 0, Surveys.Review(2, "First, changed."));
        (await ReadAsync()).Should().Equal("Third.", "Second.", "First, changed.");
        (await ReadRatingAsync()).Should().Be(Rating(3, 12), "the change moved the stars too");

        await ChangeAsync(surveyed, 1, Surveys.Review(5));
        (await ReadAsync()).Should().Equal("Third.", "First, changed.");
        (await ReadRatingAsync()).Should().Be(Rating(3, 12));
    }

    private static PublicRating Rating(int ratings, int stars) => PublicRating.Create(ratings, stars).ShouldBeSuccess();

    private async Task RatedAsync(TrainerId trainer, TrainingId training, int trainerStars, int trainingStars)
    {
        var surveyed = await PublishedSessions.SurveyedAsync(_store, trainer, 1, CompletedAt, training: training);
        await PublishedSessions.AnswerAsync(
            _store, surveyed, surveyed.Present[0], CompletedAt, trainerStars: trainerStars, trainingStars: trainingStars);
    }

    private async Task ChangeAsync(SurveyedSession surveyed, int participant, SubjectReview onTheTrainer)
    {
        await using var context = _store.OpenSession();
        var answers = new FeedbackAnswerRepository(context);
        var survey = (await new FeedbackSurveyRepository(context).GetBySessionAsync(surveyed.Session.Id))!;
        var enrollment = surveyed.Present[participant];
        var answer = (await answers.GetOwnAsync(enrollment.Id, enrollment.Participant))!;
        answer.Change(survey, onTheTrainer, Surveys.Review(3), null, CompletedAt).ShouldBeSuccess();
        answers.Update(answer);
        await new SchedulingUnitOfWork(context).SaveChangesAsync();
    }

    private async Task<IEnumerable<string?>> ReadAsync()
    {
        await using var context = _store.OpenSession();
        var page = await new FeedbackAnswerRepository(context).GetTrainerCommentsPageAsync(_trainer, new PageRequest());
        return page.Items.Select(answer => answer.TrainerReview.Comment);
    }

    private async Task<PublicRating?> ReadRatingAsync()
    {
        await using var context = _store.OpenSession();
        return await new FeedbackAnswerRepository(context).GetTrainerRatingAsync(_trainer);
    }
}
