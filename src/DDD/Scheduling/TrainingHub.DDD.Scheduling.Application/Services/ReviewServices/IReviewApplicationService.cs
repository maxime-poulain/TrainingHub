using TrainingHub.Shared.Common.Pagination;
using TrainingHub.Shared.Scheduling.Application.Dtos.Feedback;

namespace TrainingHub.DDD.Scheduling.Application.Services.ReviewServices;

/// <summary>What anybody may read of the opinions participants gave (ADR 0223).</summary>
public interface IReviewApplicationService
{
    /// <summary>
    /// Reads the rating of a training and one page of the comments on it, the latest first.
    /// </summary>
    /// <param name="trainingId">The training.</param>
    /// <param name="paging">The page of comments asked for.</param>
    /// <param name="cancellationToken">A token to cancel the read.</param>
    /// <returns>The reviews, or <see langword="null"/> when the training is not on offer.</returns>
    Task<PublicReviewsDto?> GetByTrainingAsync(
        Guid trainingId, PageRequest paging, CancellationToken cancellationToken = default);

    /// <summary>
    /// Reads the rating of a trainer and one page of the comments on them, the latest first.
    /// </summary>
    /// <param name="trainerId">The trainer.</param>
    /// <param name="paging">The page of comments asked for.</param>
    /// <param name="cancellationToken">A token to cancel the read.</param>
    /// <returns>The reviews, or <see langword="null"/> when the trainer has no public page.</returns>
    Task<PublicReviewsDto?> GetByTrainerAsync(
        Guid trainerId, PageRequest paging, CancellationToken cancellationToken = default);
}
