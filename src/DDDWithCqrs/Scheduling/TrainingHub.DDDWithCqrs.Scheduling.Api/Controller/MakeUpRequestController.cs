using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using TrainingHub.DDDWithCqrs.Scheduling.Api.Mappings;
using TrainingHub.Shared.Api.Authorization;
using TrainingHub.Shared.Api.Contracts;
using TrainingHub.Shared.Api.Contracts.Mappings;
using TrainingHub.Shared.Api.Contracts.Pagination;
using TrainingHub.Shared.Api.Controllers;
using TrainingHub.Shared.CQS;
using TrainingHub.Shared.Scheduling.Api.Contracts.MakeUps;
using TrainingHub.Shared.Scheduling.Api.Contracts.Mappings;
using TrainingHub.Shared.Scheduling.Api.Http;

namespace TrainingHub.DDDWithCqrs.Scheduling.Api.Controller;

/// <summary>What the trainers who give a training answer to the participants who missed one of its classes.</summary>
[ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
public sealed class MakeUpRequestController(ICommandDispatcher commands, IQueryDispatcher queries) : ApiControllerBase
{
    /// <summary>
    /// Pages what is open for the trainings the caller gives: requests to answer, proposals to be confirmed and
    /// places booked in classes to come, oldest request first.
    /// </summary>
    [HttpGet]
    [ProducesResponseType(typeof(PagedHttpResponse<MakeUpRequestHttpResponse>), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status400BadRequest)]
    public async Task<ActionResult<PagedHttpResponse<MakeUpRequestHttpResponse>>> GetMakeUpRequestsAsync(
        [FromQuery] PaginationHttpRequest pagination, CancellationToken cancellationToken = default)
    {
        var page = await queries.DispatchAsync(pagination.ToMakeUpRequestsQuery(), cancellationToken);

        return Ok(page.ToHttp(items => items.ToHttp()));
    }

    /// <summary>
    /// Designates a class of one of the caller's sessions as equivalent, and holds its place for the three days the
    /// participant has to answer: in the room while it has one, and otherwise remotely.
    /// </summary>
    /// <returns>
    /// 204 once the participant is asked, 400 when the class cannot host them, has no free place, would leave
    /// fewer places than its minimum or belongs to a session whose enrollment has not opened, 404 for an unknown
    /// request or another trainer's session, 409 when the request was answered meanwhile.
    /// </returns>
    [Authorize(Policy = ActiveTrainerPolicy.Name)]
    [HttpPost("{makeUpId:guid}/proposal")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status400BadRequest)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status404NotFound)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status409Conflict)]
    public async Task<ActionResult> ProposeMakeUpAsync(
        [NotEmptyIdentifier] Guid makeUpId,
        [FromBody] MakeUpClassHttpRequest request,
        CancellationToken cancellationToken = default)
    {
        var result = await commands.DispatchAsync(request.ToCommand(makeUpId), cancellationToken);

        return result.Match<ActionResult>(NoContent, this.RefusedMakeUp);
    }

    /// <summary>Refuses a request for a training the caller gives.</summary>
    /// <returns>204, 404 for an unknown request or another trainer's training, 409 when it was answered meanwhile.</returns>
    [Authorize(Policy = ActiveTrainerPolicy.Name)]
    [HttpPost("{makeUpId:guid}/refusal")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status400BadRequest)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status404NotFound)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status409Conflict)]
    public async Task<ActionResult> RefuseMakeUpAsync(
        [NotEmptyIdentifier] Guid makeUpId, CancellationToken cancellationToken = default)
    {
        var result = await commands.DispatchAsync(HttpToApplicationMappings.ToRefuseMakeUpCommand(makeUpId), cancellationToken);

        return result.Match<ActionResult>(NoContent, this.RefusedMakeUp);
    }
}
