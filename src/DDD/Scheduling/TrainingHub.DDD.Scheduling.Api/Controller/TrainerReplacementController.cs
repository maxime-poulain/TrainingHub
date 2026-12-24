using Microsoft.AspNetCore.Authorization;
using TrainingHub.Shared.Api.Authorization;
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
[Authorize(Policy = MemberPolicy.Name)]
[ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
public sealed class TrainerReplacementController(ITrainerReplacementApplicationService service) : ApiControllerBase
{
    /// <summary>See published duties and invitations.</summary>
    [HttpGet]
    [ProducesResponseType(typeof(PagedHttpResponse<ReplacementSessionHttpResponse>), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status400BadRequest)]
    public async Task<ActionResult<PagedHttpResponse<ReplacementSessionHttpResponse>>> GetReplacementSessionsAsync(
        [FromQuery] PaginationHttpRequest? pagination, CancellationToken cancellationToken = default)
    {
        var page = await service.GetAsync(false, pagination.ToPageRequest(), cancellationToken);
        return Ok(page.ToHttp(items => items.ToHttp()));
    }

    /// <summary>Read what participants asked to have arranged, for the classes the caller is responsible for or teaches as a replacement.</summary>
    /// <param name="trainingSessionId">The session the route names.</param>
    /// <param name="pagination">The page asked for.</param>
    /// <param name="cancellationToken">Cancellation token for the asynchronous operation.</param>
    /// <returns>200 with the oldest request first, 404 for a session that is not published or not the caller's to organize or teach.</returns>
    [HttpGet("{trainingSessionId:guid}/accommodations")]
    [ProducesResponseType(typeof(PagedHttpResponse<AccommodationRequestHttpResponse>), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status400BadRequest)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status404NotFound)]
    public async Task<ActionResult<PagedHttpResponse<AccommodationRequestHttpResponse>>> GetAccommodationRequestsAsync(
        [NotEmptyIdentifier] Guid trainingSessionId,
        [FromQuery] PaginationHttpRequest? pagination,
        CancellationToken cancellationToken = default)
    {
        var requests = await service.GetAccommodationRequestsAsync(
            trainingSessionId, false, pagination.ToPageRequest(), cancellationToken);
        return requests is null ? NotFound() : Ok(requests.ToHttp(items => items.ToHttp()));
    }

    /// <summary>Propose a replacement invitation.</summary>
    [Authorize(Policy = ActiveTrainerPolicy.Name)]
    [HttpPost("propose")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status400BadRequest)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status404NotFound)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status409Conflict)]
    public async Task<ActionResult> ProposeTrainerReplacementAsync(
        [FromBody] ReplacementProposalHttpRequest request, CancellationToken cancellationToken = default)
    {
        var result = await service.ProposeAsync(request.ToApplicationRequest(), false, cancellationToken);
        return result.Match<ActionResult>(NoContent, Refused);
    }

    /// <summary>Answer a replacement invitation.</summary>
    [Authorize(Policy = ActiveTrainerPolicy.Name)]
    [HttpPost("answer")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status400BadRequest)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status404NotFound)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status409Conflict)]
    public async Task<ActionResult> AnswerTrainerReplacementAsync(
        [FromBody] ReplacementAnswerHttpRequest request, CancellationToken cancellationToken = default)
    {
        var result = await service.AnswerAsync(request.TrainingSessionId, request.InvitationId, request.Accept.GetValueOrDefault(), cancellationToken);
        return result.Match<ActionResult>(NoContent, Refused);
    }

    /// <summary>
    /// Take back the absence reported for a class no colleague agreed to teach. Its trainer teaches it as
    /// planned, and a colleague still considering it is told they are no longer needed.
    /// </summary>
    [Authorize(Policy = ActiveTrainerPolicy.Name)]
    [HttpPost("take-back")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status400BadRequest)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status404NotFound)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status409Conflict)]
    public async Task<ActionResult> TakeBackAbsenceAsync(
        [FromBody] OwnClassHttpRequest request, CancellationToken cancellationToken = default)
    {
        var result = await service.TakeBackAbsenceAsync(request.ToApplicationRequest(), false, cancellationToken);
        return result.Match<ActionResult>(NoContent, Refused);
    }

    /// <summary>
    /// Ask the colleague who agreed to teach a class to give it back. They remain its trainer unless they
    /// agree before it starts.
    /// </summary>
    [Authorize(Policy = ActiveTrainerPolicy.Name)]
    [HttpPost("request-return")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status400BadRequest)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status404NotFound)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status409Conflict)]
    public async Task<ActionResult> RequestClassReturnAsync(
        [FromBody] OwnClassHttpRequest request, CancellationToken cancellationToken = default)
    {
        var result = await service.RequestReturnAsync(request.ToApplicationRequest(), cancellationToken);
        return result.Match<ActionResult>(NoContent, Refused);
    }

    /// <summary>
    /// Give up a class the caller agreed to teach, until it starts. It awaits cover again and its trainer is
    /// told. Anybody else reads 404.
    /// </summary>
    [Authorize(Policy = ActiveTrainerPolicy.Name)]
    [HttpPost("give-up")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status400BadRequest)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status404NotFound)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status409Conflict)]
    public async Task<ActionResult> GiveUpClassAsync(
        [FromBody] OwnClassHttpRequest request, CancellationToken cancellationToken = default)
    {
        var result = await service.GiveUpAsync(request.ToApplicationRequest(), cancellationToken);
        return result.Match<ActionResult>(NoContent, Refused);
    }

    /// <summary>Confirm a postponement now, without proposing a replacement or a new date.</summary>
    [Authorize(Policy = ActiveTrainerPolicy.Name)]
    [HttpPost("postpone")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status400BadRequest)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status404NotFound)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status409Conflict)]
    public async Task<ActionResult> PostponeOccurrenceAsync(
        [FromBody] PostponeOccurrenceHttpRequest request, CancellationToken cancellationToken = default)
    {
        var result = await service.PostponeAsync(request.ToApplicationRequest(), false, cancellationToken);
        return result.Match<ActionResult>(NoContent, Refused);
    }

    /// <summary>
    /// Hold one class in another place. Its date and the other classes stay as they are, and the
    /// participants expected in the room are told.
    /// </summary>
    [Authorize(Policy = ActiveTrainerPolicy.Name)]
    [HttpPost("venue")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status400BadRequest)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status404NotFound)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status409Conflict)]
    public async Task<ActionResult> ChangeOccurrenceVenueAsync(
        [FromBody] ChangeOccurrenceVenueHttpRequest request, CancellationToken cancellationToken = default)
    {
        var result = await service.ChangeOccurrenceVenueAsync(request.ToApplicationRequest(), false, cancellationToken);
        return result.Match<ActionResult>(NoContent, Refused);
    }

    /// <summary>
    /// Call off one class for good. The session goes on with its other classes, and its participants
    /// are told.
    /// </summary>
    [Authorize(Policy = ActiveTrainerPolicy.Name)]
    [HttpPost("cancel")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status400BadRequest)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status404NotFound)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status409Conflict)]
    public async Task<ActionResult> CancelOccurrenceAsync(
        [FromBody] CancelOccurrenceHttpRequest request, CancellationToken cancellationToken = default)
    {
        var result = await service.CancelOccurrenceAsync(request.ToApplicationRequest(), false, cancellationToken);
        return result.Match<ActionResult>(NoContent, Refused);
    }

    private ActionResult Refused(IReadOnlyErrorCollection errors)
        => errors.Any(error => error.ErrorCode == ErrorCodes.NotFound)
            ? NotFound()
            : this.Problem(errors.Any(error => error.ErrorCode == ErrorCodes.ConcurrencyConflict)
                ? StatusCodes.Status409Conflict
                : StatusCodes.Status400BadRequest, errors);
}
