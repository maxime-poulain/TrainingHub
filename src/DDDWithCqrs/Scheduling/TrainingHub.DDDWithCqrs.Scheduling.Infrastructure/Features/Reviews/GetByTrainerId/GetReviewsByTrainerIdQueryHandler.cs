using TrainingHub.DDDWithCqrs.Scheduling.Application.Features.Reviews.GetByTrainerId;
using TrainingHub.Shared.Application.Queries;
using TrainingHub.Shared.CQS;
using TrainingHub.Shared.Infrastructure.Pagination;
using TrainingHub.Shared.Scheduling.Application.Dtos.Feedback;
using TrainingHub.Shared.Scheduling.Application.Projections;
using TrainingHub.Shared.Scheduling.Domain;
using TrainingHub.Shared.Scheduling.Infrastructure.Reviews;
using TrainingHub.Shared.Scheduling.Infrastructure.ThirdParty.EfCore;

namespace TrainingHub.DDDWithCqrs.Scheduling.Infrastructure.Features.Reviews.GetByTrainerId;

/// <summary>
/// Reads the public reviews of a trainer, columns projected, through the definition the layered stack's
/// repository uses too (ADR 0223).
/// </summary>
/// <param name="schedulingDbContext">The Scheduling context, read and never written here.</param>
/// <param name="pageQuery">Whether the trainer has a public page, which the Catalog says.</param>
public sealed class GetReviewsByTrainerIdQueryHandler(
    SchedulingDbContext schedulingDbContext, ITrainerPublicPageQuery pageQuery)
    : IQueryHandler<GetReviewsByTrainerIdQuery, PublicReviewsDto?>
{
    /// <summary>
    /// Runs the query.
    /// </summary>
    /// <param name="request">The query.</param>
    /// <param name="cancellationToken">A token to cancel the read.</param>
    /// <returns>The reviews, or <see langword="null"/> when the trainer has no public page.</returns>
    public async ValueTask<PublicReviewsDto?> Handle(
        GetReviewsByTrainerIdQuery request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);

        var published = await pageQuery.FindWithPublicPageAsync([request.TrainerId], cancellationToken);
        if (!published.Contains(request.TrainerId))
        {
            return null;
        }

        var trainerId = TrainerId.Create(request.TrainerId);
        var rating = await schedulingDbContext.GetTrainerRatingAsync(trainerId, cancellationToken);
        var comments = await schedulingDbContext.CommentsOn(trainerId)
            .ToPagedResultAsync(FeedbackProjections.ToTrainerCommentExpression(), request.Paging, cancellationToken);

        return FeedbackProjections.ToPublicReviewsDto(rating, comments);
    }
}
