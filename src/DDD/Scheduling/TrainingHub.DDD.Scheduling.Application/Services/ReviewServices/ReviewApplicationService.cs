using TrainingHub.Shared.Application.Queries;
using TrainingHub.Shared.Common.Pagination;
using TrainingHub.Shared.Scheduling.Application.Dtos.Feedback;
using TrainingHub.Shared.Scheduling.Application.Projections;
using TrainingHub.Shared.Scheduling.Domain;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.FeedbackAnswerAggregate;

namespace TrainingHub.DDD.Scheduling.Application.Services.ReviewServices;

/// <summary>
/// Reads the public reviews through the repository's named questions, and maps them.
/// </summary>
/// <remarks>
/// The Catalog says whether the training or the trainer has a public page now. Reviews appear and disappear with
/// that page, and nothing is changed here when it does (ADR 0223).
/// </remarks>
/// <param name="answers">Where the answers are found.</param>
/// <param name="offerQuery">Whether a training is on offer.</param>
/// <param name="pageQuery">Whether a trainer has a public page.</param>
public sealed class ReviewApplicationService(
    IFeedbackAnswerRepository answers,
    ITrainingOfferQuery offerQuery,
    ITrainerPublicPageQuery pageQuery)
    : IReviewApplicationService
{
    /// <inheritdoc />
    public async Task<PublicReviewsDto?> GetByTrainingAsync(
        Guid trainingId, PageRequest paging, CancellationToken cancellationToken = default)
    {
        if (!await offerQuery.IsOnOfferAsync(trainingId, cancellationToken))
        {
            return null;
        }

        var training = TrainingId.Create(trainingId);
        var rating = await answers.GetTrainingRatingAsync(training, cancellationToken);
        var comments = await answers.GetTrainingCommentsPageAsync(training, paging, cancellationToken);

        return FeedbackProjections.ToPublicReviewsDto(
            rating, comments.Map(FeedbackProjections.ToTrainingCommentExpression().Compile()));
    }

    /// <inheritdoc />
    public async Task<PublicReviewsDto?> GetByTrainerAsync(
        Guid trainerId, PageRequest paging, CancellationToken cancellationToken = default)
    {
        var published = await pageQuery.FindWithPublicPageAsync([trainerId], cancellationToken);
        if (!published.Contains(trainerId))
        {
            return null;
        }

        var trainer = TrainerId.Create(trainerId);
        var rating = await answers.GetTrainerRatingAsync(trainer, cancellationToken);
        var comments = await answers.GetTrainerCommentsPageAsync(trainer, paging, cancellationToken);

        return FeedbackProjections.ToPublicReviewsDto(
            rating, comments.Map(FeedbackProjections.ToTrainerCommentExpression().Compile()));
    }
}
