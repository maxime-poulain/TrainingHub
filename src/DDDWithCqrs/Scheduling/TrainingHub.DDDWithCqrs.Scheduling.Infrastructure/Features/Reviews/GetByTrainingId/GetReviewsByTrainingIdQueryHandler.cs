using TrainingHub.DDDWithCqrs.Scheduling.Application.Features.Reviews.GetByTrainingId;
using TrainingHub.Shared.Application.Queries;
using TrainingHub.Shared.CQS;
using TrainingHub.Shared.Infrastructure.Pagination;
using TrainingHub.Shared.Scheduling.Application.Dtos.Feedback;
using TrainingHub.Shared.Scheduling.Application.Projections;
using TrainingHub.Shared.Scheduling.Domain;
using TrainingHub.Shared.Scheduling.Infrastructure.Reviews;
using TrainingHub.Shared.Scheduling.Infrastructure.ThirdParty.EfCore;

namespace TrainingHub.DDDWithCqrs.Scheduling.Infrastructure.Features.Reviews.GetByTrainingId;

/// <summary>
/// Reads the public reviews of a training, columns projected, through the definition the layered stack's
/// repository uses too (ADR 0223).
/// </summary>
/// <param name="schedulingDbContext">The Scheduling context, read and never written here.</param>
/// <param name="offerQuery">Whether the training is on offer, which the Catalog says.</param>
public sealed class GetReviewsByTrainingIdQueryHandler(
    SchedulingDbContext schedulingDbContext, ITrainingOfferQuery offerQuery)
    : IQueryHandler<GetReviewsByTrainingIdQuery, PublicReviewsDto?>
{
    /// <summary>
    /// Runs the query.
    /// </summary>
    /// <param name="request">The query.</param>
    /// <param name="cancellationToken">A token to cancel the read.</param>
    /// <returns>The reviews, or <see langword="null"/> when the training is not on offer.</returns>
    public async ValueTask<PublicReviewsDto?> Handle(
        GetReviewsByTrainingIdQuery request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);

        if (!await offerQuery.IsOnOfferAsync(request.TrainingId, cancellationToken))
        {
            return null;
        }

        var trainingId = TrainingId.Create(request.TrainingId);
        var rating = await schedulingDbContext.GetTrainingRatingAsync(trainingId, cancellationToken);
        var comments = await schedulingDbContext.CommentsOn(trainingId)
            .ToPagedResultAsync(FeedbackProjections.ToTrainingCommentExpression(), request.Paging, cancellationToken);

        return FeedbackProjections.ToPublicReviewsDto(rating, comments);
    }
}
