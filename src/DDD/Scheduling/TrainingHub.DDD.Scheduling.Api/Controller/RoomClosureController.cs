using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using TrainingHub.DDD.Scheduling.Application.Services.RoomClosureServices;
using TrainingHub.Shared.Api.Contracts;
using TrainingHub.Shared.Api.Contracts.Mappings;
using TrainingHub.Shared.Api.Contracts.Pagination;
using TrainingHub.Shared.Api.Controllers;
using TrainingHub.Shared.Api.Http;
using TrainingHub.Shared.Scheduling.Api.Contracts.Mappings;
using TrainingHub.Shared.Scheduling.Api.Contracts.RoomClosures;
using TrainingHub.Shared.Scheduling.Api.Http;

namespace TrainingHub.DDD.Scheduling.Api.Controller;

/// <summary>
/// The periods during which rooms cannot be booked, for maintenance or a closed site (ADR 0205).
/// </summary>
[Route("Administration/room-closures")]
[ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
public sealed class RoomClosureController(IRoomClosureApplicationService service) : AdministrationControllerBase
{
    /// <summary>Lists every closure with the classes it affects, the latest period first.</summary>
    [HttpGet]
    [ProducesResponseType(typeof(PagedHttpResponse<RoomClosureHttpResponse>), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status400BadRequest)]
    public async Task<ActionResult<PagedHttpResponse<RoomClosureHttpResponse>>> GetRoomClosuresAsync(
        [FromQuery] PaginationHttpRequest? pagination, CancellationToken cancellationToken = default)
    {
        var page = await service.GetPageAsync(pagination.ToPageRequest(), cancellationToken);

        return Ok(page.ToHttp(items => items.ToHttp()));
    }

    /// <summary>Reads one closure with the classes it affects.</summary>
    /// <returns>200 with the closure, 404 when there is none.</returns>
    [HttpGet("{roomClosureId:guid}")]
    [ProducesResponseType(typeof(RoomClosureHttpResponse), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status400BadRequest)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status404NotFound)]
    public async Task<ActionResult<RoomClosureHttpResponse>> GetRoomClosureByIdAsync(
        [NotEmptyIdentifier] Guid roomClosureId, CancellationToken cancellationToken = default)
        => await service.GetByIdAsync(roomClosureId, cancellationToken) is { } closure
            ? Ok(closure.ToHttp())
            : NotFound();

    /// <summary>
    /// Closes rooms for whole days. New bookings in them are refused, and the classes already booked stay
    /// where they are: their trainers are told, and the closure lists them.
    /// </summary>
    /// <returns>
    /// 201 with the identifier and the address of the closure, 400 when a room code, the days or the reason is
    /// invalid, or the last day has passed.
    /// </returns>
    [HttpPost]
    [ProducesResponseType(typeof(Guid), StatusCodes.Status201Created)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status400BadRequest)]
    public async Task<ActionResult<Guid>> DeclareRoomClosureAsync(
        [FromBody] DeclareRoomClosureHttpRequest request, CancellationToken cancellationToken = default)
    {
        var result = await service.CreateAsync(request.ToApplicationRequest(), cancellationToken);

        return result.Match<ActionResult<Guid>>(
            roomClosureId => CreatedAtAction("GetRoomClosureById", new { roomClosureId }, roomClosureId),
            errors => this.Problem(StatusCodes.Status400BadRequest, errors));
    }

    /// <summary>Opens the rooms of a closure again before its last day has passed.</summary>
    /// <returns>204 once the rooms can be booked, 404 when there is no such closure, 409 when it is lifted or over.</returns>
    [HttpPost("{roomClosureId:guid}/lift")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status400BadRequest)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status404NotFound)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status409Conflict)]
    public async Task<ActionResult> LiftRoomClosureAsync(
        [NotEmptyIdentifier] Guid roomClosureId, CancellationToken cancellationToken = default)
    {
        var result = await service.LiftAsync(roomClosureId, cancellationToken);

        return result.Match<ActionResult>(NoContent, this.RefusedLift);
    }
}
