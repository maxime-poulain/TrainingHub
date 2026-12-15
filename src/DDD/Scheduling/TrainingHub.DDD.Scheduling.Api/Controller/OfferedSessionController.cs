using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using TrainingHub.DDD.Scheduling.Application.Services.OfferedSessionServices;
using TrainingHub.Shared.Api.Contracts;
using TrainingHub.Shared.Api.Contracts.Mappings;
using TrainingHub.Shared.Api.Contracts.Pagination;
using TrainingHub.Shared.Api.Controllers;
using TrainingHub.Shared.Scheduling.Api.Contracts.Mappings;
using TrainingHub.Shared.Scheduling.Api.Contracts.TrainingSessions;

namespace TrainingHub.DDD.Scheduling.Api.Controller;

/// <summary>
/// The sessions a training is offered in, as anybody reads them before enrolling (ADR 0128).
/// </summary>
/// <remarks>
/// <see cref="AnonymousControllerBase"/>: a visitor choosing a date is not asked to sign in first,
/// and a member reads exactly what a visitor does. Enrolling is a member's, at <c>/Enrollment</c>.
/// </remarks>
/// <param name="offeredSessionApplicationService">Application service for the offer's read.</param>
public sealed class OfferedSessionController(IOfferedSessionApplicationService offeredSessionApplicationService)
    : AnonymousControllerBase
{
    /// <summary>
    /// Retrieves one page of the sessions a training is offered in: published, open to newcomers,
    /// their enrollment not closed yet, the enrollment closing soonest first.
    /// </summary>
    /// <param name="trainingId">The training the route names.</param>
    /// <param name="pagination">The page asked for.</param>
    /// <param name="cancellationToken">Cancellation token for the asynchronous operation.</param>
    /// <returns>
    /// 200 OK with the page, empty for a training with no offered session — or no such training.
    /// 400 Bad Request on a malformed identifier, or a page or a size out of range.
    /// </returns>
    /// <remarks>
    /// An unknown training answers an empty page rather than 404: the read is about sessions, and
    /// whether a training exists is the catalog's to say.
    /// </remarks>
    [HttpGet("trainings/{trainingId:guid}")]
    [ProducesResponseType(typeof(PagedHttpResponse<OfferedSessionHttpResponse>), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status400BadRequest)]
    public async Task<ActionResult<PagedHttpResponse<OfferedSessionHttpResponse>>> GetOfferedSessionsByTrainingAsync(
        [NotEmptyIdentifier] Guid trainingId,
        [FromQuery] PaginationHttpRequest pagination,
        CancellationToken cancellationToken = default)
    {
        var page = await offeredSessionApplicationService.GetByTrainingAsync(
            trainingId, pagination.ToPageRequest(), cancellationToken);

        return Ok(page.ToHttp(sessions => sessions.ToHttp()));
    }
}
