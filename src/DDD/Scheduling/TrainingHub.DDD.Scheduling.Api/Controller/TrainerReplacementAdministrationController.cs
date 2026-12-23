using TrainingHub.DDD.Scheduling.Application.Services.TrainerReplacementServices;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using TrainingHub.DDD.Scheduling.Api.Mappings;
using TrainingHub.Shared.Api.Contracts.Mappings;
using TrainingHub.Shared.Api.Contracts.Pagination;
using TrainingHub.Shared.Api.Controllers;
using TrainingHub.Shared.Api.Http;
using TrainingHub.Shared.Api.Contracts;
using TrainingHub.Shared.Common.Errors;
using TrainingHub.Shared.Scheduling.Api.Contracts.Accommodations;
using TrainingHub.Shared.Scheduling.Api.Contracts.Mappings;
using TrainingHub.Shared.Scheduling.Api.Contracts.Replacements;

namespace TrainingHub.DDD.Scheduling.Api.Controller;

/// <summary>Temporary teaching assignments for selected occurrences.</summary>
[Route("Administration/replacements")]
[ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
public sealed class TrainerReplacementAdministrationController(ITrainerReplacementApplicationService service) : AdministrationControllerBase
{
    /// <summary>See published duties and invitations.</summary>
    [HttpGet]
    [ProducesResponseType(typeof(PagedHttpResponse<ReplacementSessionHttpResponse>), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status400BadRequest)]
    public async Task<ActionResult<PagedHttpResponse<ReplacementSessionHttpResponse>>> GetReplacementSessionsForAdministrationAsync(
        [FromQuery] PaginationHttpRequest? pagination, CancellationToken cancellationToken = default)
    {
        var page = await service.GetAsync(true, pagination.ToPageRequest(), cancellationToken);
        return Ok(page.ToHttp(items => items.ToHttp()));
    }

    /// <summary>Read what participants asked to have arranged, for every class of a session.</summary>
    /// <param name="trainingSessionId">The session the route names.</param>
    /// <param name="pagination">The page asked for.</param>
    /// <param name="cancellationToken">Cancellation token for the asynchronous operation.</param>
    /// <returns>200 with the oldest request first, 404 for a session that is not published or not the caller's to organize or teach.</returns>
    [HttpGet("{trainingSessionId:guid}/accommodations")]
    [ProducesResponseType(typeof(PagedHttpResponse<AccommodationRequestHttpResponse>), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status400BadRequest)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status404NotFound)]
    public async Task<ActionResult<PagedHttpResponse<AccommodationRequestHttpResponse>>> GetAccommodationRequestsForAdministrationAsync(
        [NotEmptyIdentifier] Guid trainingSessionId,
        [FromQuery] PaginationHttpRequest? pagination,
        CancellationToken cancellationToken = default)
    {
        var requests = await service.GetAccommodationRequestsAsync(
            trainingSessionId, true, pagination.ToPageRequest(), cancellationToken);
        return requests is null ? NotFound() : Ok(requests.ToHttp(items => items.ToHttp()));
    }

    /// <summary>Propose a replacement invitation.</summary>
    [HttpPost("propose")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status400BadRequest)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status404NotFound)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status409Conflict)]
    public async Task<ActionResult> ProposeTrainerReplacementForAdministrationAsync(
        [FromBody] ReplacementProposalHttpRequest request, CancellationToken cancellationToken = default)
    {
        var result = await service.ProposeAsync(request.ToApplicationRequest(), true, cancellationToken);
        return result.Match<ActionResult>(NoContent, Refused);
    }

    /// <summary>
    /// Take back the absence reported for a class no colleague agreed to teach. Its trainer teaches it as
    /// planned, and a colleague still considering it is told they are no longer needed.
    /// </summary>
    [HttpPost("take-back")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status400BadRequest)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status404NotFound)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status409Conflict)]
    public async Task<ActionResult> TakeBackAbsenceForAdministrationAsync(
        [FromBody] OwnClassHttpRequest request, CancellationToken cancellationToken = default)
    {
        var result = await service.TakeBackAbsenceAsync(request.ToApplicationRequest(), true, cancellationToken);
        return result.Match<ActionResult>(NoContent, Refused);
    }

    /// <summary>Confirm a postponement now, without proposing a replacement or a new date.</summary>
    [HttpPost("postpone")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status400BadRequest)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status404NotFound)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status409Conflict)]
    public async Task<ActionResult> PostponeOccurrenceForAdministrationAsync(
        [FromBody] PostponeOccurrenceHttpRequest request, CancellationToken cancellationToken = default)
    {
        var result = await service.PostponeAsync(request.ToApplicationRequest(), true, cancellationToken);
        return result.Match<ActionResult>(NoContent, Refused);
    }

    /// <summary>
    /// Hold one class in another place. Its date and the other classes stay as they are, and the
    /// participants expected in the room are told.
    /// </summary>
    [HttpPost("venue")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status400BadRequest)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status404NotFound)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status409Conflict)]
    public async Task<ActionResult> ChangeOccurrenceVenueForAdministrationAsync(
        [FromBody] ChangeOccurrenceVenueHttpRequest request, CancellationToken cancellationToken = default)
    {
        var result = await service.ChangeOccurrenceVenueAsync(request.ToApplicationRequest(), true, cancellationToken);
        return result.Match<ActionResult>(NoContent, Refused);
    }

    /// <summary>
    /// Call off one class for good. The session goes on with its other classes, and its participants
    /// are told.
    /// </summary>
    [HttpPost("cancel")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status400BadRequest)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status404NotFound)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status409Conflict)]
    public async Task<ActionResult> CancelOccurrenceForAdministrationAsync(
        [FromBody] CancelOccurrenceHttpRequest request, CancellationToken cancellationToken = default)
    {
        var result = await service.CancelOccurrenceAsync(request.ToApplicationRequest(), true, cancellationToken);
        return result.Match<ActionResult>(NoContent, Refused);
    }

    private ActionResult Refused(IReadOnlyErrorCollection errors)
        => errors.Any(error => error.ErrorCode == ErrorCodes.NotFound)
            ? NotFound()
            : this.Problem(errors.Any(error => error.ErrorCode == ErrorCodes.ConcurrencyConflict)
                ? StatusCodes.Status409Conflict
                : StatusCodes.Status400BadRequest, errors);
}
