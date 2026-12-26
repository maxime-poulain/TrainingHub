using TrainingHub.Shared.Common.Pagination;
using TrainingHub.Shared.CQS;
using TrainingHub.Shared.Scheduling.Application.Dtos.Feedback;

namespace TrainingHub.DDDWithCqrs.Scheduling.Application.Features.Reviews.GetByTrainerId;

/// <summary>
/// Reads the rating of a trainer and one page of the comments on them, as anybody reads them (ADR 0223).
/// </summary>
/// <remarks>The answer is <see langword="null"/> when the trainer has no public page.</remarks>
public sealed class GetReviewsByTrainerIdQuery : IQuery<PublicReviewsDto?>
{
    /// <summary>The trainer.</summary>
    public Guid TrainerId { get; init; }

    /// <summary>The page of comments asked for.</summary>
    public PageRequest Paging { get; init; } = new();
}
