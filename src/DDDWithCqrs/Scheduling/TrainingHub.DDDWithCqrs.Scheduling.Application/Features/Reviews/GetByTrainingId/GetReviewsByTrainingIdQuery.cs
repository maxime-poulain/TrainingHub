using TrainingHub.Shared.Common.Pagination;
using TrainingHub.Shared.CQS;
using TrainingHub.Shared.Scheduling.Application.Dtos.Feedback;

namespace TrainingHub.DDDWithCqrs.Scheduling.Application.Features.Reviews.GetByTrainingId;

/// <summary>
/// Reads the rating of a training and one page of the comments on it, as anybody reads them (ADR 0223).
/// </summary>
/// <remarks>The answer is <see langword="null"/> when the training is not on offer.</remarks>
public sealed class GetReviewsByTrainingIdQuery : IQuery<PublicReviewsDto?>
{
    /// <summary>The training.</summary>
    public Guid TrainingId { get; init; }

    /// <summary>The page of comments asked for.</summary>
    public PageRequest Paging { get; init; } = new();
}
