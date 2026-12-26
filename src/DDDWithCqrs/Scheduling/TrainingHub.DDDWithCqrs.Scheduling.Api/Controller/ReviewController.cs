using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using TrainingHub.DDDWithCqrs.Scheduling.Api.Mappings;
using TrainingHub.Shared.Api.Contracts;
using TrainingHub.Shared.Api.Contracts.Pagination;
using TrainingHub.Shared.Api.Controllers;
using TrainingHub.Shared.CQS;
using TrainingHub.Shared.Scheduling.Api.Contracts.Feedback;
using TrainingHub.Shared.Scheduling.Api.Contracts.Mappings;

namespace TrainingHub.DDDWithCqrs.Scheduling.Api.Controller;

/// <summary>
/// What participants think of a training or of a trainer, as anybody reads it on their public pages (ADR 0223).
/// </summary>
/// <remarks>
/// <see cref="AnonymousControllerBase"/>: a visitor chooses a training before signing in. The Catalog publishes
/// the pages and Scheduling holds the answers, so the reviews are read here, beside the offered sessions.
/// </remarks>
/// <param name="queryDispatcher">Carries the queries to their handlers.</param>
public sealed class ReviewController(IQueryDispatcher queryDispatcher)
    : AnonymousControllerBase
{
    /// <summary>
    /// Retrieves the average rating of a training and one page of the comments on it, the latest first.
    /// </summary>
    /// <param name="trainingId">The training the route names.</param>
    /// <param name="pagination">The page of comments asked for.</param>
    /// <param name="cancellationToken">Cancellation token for the asynchronous operation.</param>
    /// <returns>
    /// 200 OK with the reviews, without a rating while nobody has given one.
    /// 400 Bad Request on a malformed identifier, or a page or a size out of range.
    /// 404 Not Found when the training is not on offer, whether it exists or not.
    /// </returns>
    [HttpGet("trainings/{trainingId:guid}")]
    [ProducesResponseType(typeof(PublicReviewsHttpResponse), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status400BadRequest)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status404NotFound)]
    public async Task<ActionResult<PublicReviewsHttpResponse>> GetReviewsByTrainingAsync(
        [NotEmptyIdentifier] Guid trainingId,
        [FromQuery] PaginationHttpRequest pagination,
        CancellationToken cancellationToken = default)
    {
        var reviews = await queryDispatcher.DispatchAsync(
            pagination.ToGetReviewsByTrainingIdQuery(trainingId), cancellationToken);

        return reviews is null ? NotFound() : Ok(reviews.ToHttp());
    }

    /// <summary>
    /// Retrieves the average rating of a trainer and one page of the comments on them, the latest first.
    /// </summary>
    /// <param name="trainerId">The trainer the route names.</param>
    /// <param name="pagination">The page of comments asked for.</param>
    /// <param name="cancellationToken">Cancellation token for the asynchronous operation.</param>
    /// <returns>
    /// 200 OK with the reviews, without a rating while nobody has given one.
    /// 400 Bad Request on a malformed identifier, or a page or a size out of range.
    /// 404 Not Found when the trainer has no public page, whether they exist or not.
    /// </returns>
    [HttpGet("trainers/{trainerId:guid}")]
    [ProducesResponseType(typeof(PublicReviewsHttpResponse), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status400BadRequest)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status404NotFound)]
    public async Task<ActionResult<PublicReviewsHttpResponse>> GetReviewsByTrainerAsync(
        [NotEmptyIdentifier] Guid trainerId,
        [FromQuery] PaginationHttpRequest pagination,
        CancellationToken cancellationToken = default)
    {
        var reviews = await queryDispatcher.DispatchAsync(
            pagination.ToGetReviewsByTrainerIdQuery(trainerId), cancellationToken);

        return reviews is null ? NotFound() : Ok(reviews.ToHttp());
    }
}
