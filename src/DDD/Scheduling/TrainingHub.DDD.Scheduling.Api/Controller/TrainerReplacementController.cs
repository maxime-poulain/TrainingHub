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
using TrainingHub.Shared.Common.Errors;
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

    private ActionResult Refused(IReadOnlyErrorCollection errors)
        => errors.Any(error => error.ErrorCode == ErrorCodes.NotFound)
            ? NotFound()
            : this.Problem(errors.Any(error => error.ErrorCode == ErrorCodes.ConcurrencyConflict)
                ? StatusCodes.Status409Conflict
                : StatusCodes.Status400BadRequest, errors);
}
