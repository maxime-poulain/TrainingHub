using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using TrainingHub.DDDWithCqrs.Scheduling.Api.Mappings;
using TrainingHub.Shared.CQS;
using TrainingHub.Shared.Api.Authorization;
using TrainingHub.Shared.Api.Contracts;
using TrainingHub.Shared.Api.Controllers;
using TrainingHub.Shared.Api.Http;
using TrainingHub.Shared.Common.Errors;
using TrainingHub.Shared.Scheduling.Api.Contracts.Mappings;
using TrainingHub.Shared.Scheduling.Api.Contracts.TrainerCalendars;

namespace TrainingHub.DDDWithCqrs.Scheduling.Api.Controller;

/// <summary>The signed-in trainer's private calendar.</summary>
[Authorize(Policy = MemberPolicy.Name)]
[ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
public sealed class TrainerCalendarController(
    ICommandDispatcher commandDispatcher,
    IQueryDispatcher queryDispatcher) : ApiControllerBase
{
    /// <summary>Reads unavailability and the occurrences still to reschedule.</summary>
    [HttpGet]
    [ProducesEntityTag]
    [ProducesResponseType(typeof(TrainerCalendarHttpResponse), StatusCodes.Status200OK)]
    public async Task<ActionResult> GetTrainerCalendarAsync(CancellationToken cancellationToken = default)
    {
        var calendar = await queryDispatcher.DispatchAsync(
            HttpToApplicationMappings.ToGetTrainerCalendarByCurrentTrainerQuery(), cancellationToken);
        this.SetETag(calendar.RowVersion);
        return Ok(calendar.ToHttp());
    }

    /// <summary>Blocks new bookings without moving or canceling existing occurrences.</summary>
    [Authorize(Policy = ActiveTrainerPolicy.Name)]
    [HttpPost("unavailabilities")]
    [ProducesResponseType(typeof(Guid), StatusCodes.Status201Created)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status400BadRequest)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status412PreconditionFailed)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status428PreconditionRequired)]
    public async Task<ActionResult> CreateUnavailabilityAsync(
        [FromBody] UnavailabilityHttpRequest request,
        [FromHeader(Name = "If-Match")] string? ifMatch,
        CancellationToken cancellationToken = default)
    {
        if (!EntityTag.TryParse(ifMatch, out var expectedVersion))
        {
            return this.PreconditionRequired();
        }

        var command = request.ToCommand(expectedVersion);
        var result = await commandDispatcher.DispatchAsync(command, cancellationToken);
        return result.Match<ActionResult>(
            () => CreatedAtAction("GetTrainerCalendar", null, command.UnavailabilityId),
            Refused);
    }

    /// <summary>Changes a private declaration.</summary>
    [Authorize(Policy = ActiveTrainerPolicy.Name)]
    [HttpPut("unavailabilities/{unavailabilityId:guid}")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status400BadRequest)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status404NotFound)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status412PreconditionFailed)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status428PreconditionRequired)]
    public async Task<ActionResult> ChangeUnavailabilityAsync(
        [NotEmptyIdentifier] Guid unavailabilityId,
        [FromBody] UnavailabilityHttpRequest request,
        [FromHeader(Name = "If-Match")] string? ifMatch,
        CancellationToken cancellationToken = default)
    {
        if (!EntityTag.TryParse(ifMatch, out var expectedVersion))
        {
            return this.PreconditionRequired();
        }

        var command = request.ToCommand(unavailabilityId, expectedVersion);
        var result = await commandDispatcher.DispatchAsync(command, cancellationToken);
        return result.Match<ActionResult>(
            NoContent,
            Refused);
    }

    /// <summary>Removes a private declaration.</summary>
    [Authorize(Policy = ActiveTrainerPolicy.Name)]
    [HttpDelete("unavailabilities/{unavailabilityId:guid}")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status400BadRequest)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status404NotFound)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status412PreconditionFailed)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status428PreconditionRequired)]
    public async Task<ActionResult> RemoveUnavailabilityAsync(
        [NotEmptyIdentifier] Guid unavailabilityId,
        [FromHeader(Name = "If-Match")] string? ifMatch,
        CancellationToken cancellationToken = default)
    {
        if (!EntityTag.TryParse(ifMatch, out var expectedVersion))
        {
            return this.PreconditionRequired();
        }

        var command = HttpToApplicationMappings.ToRemoveUnavailabilityCommand(unavailabilityId, expectedVersion);
        var result = await commandDispatcher.DispatchAsync(command, cancellationToken);
        return result.Match<ActionResult>(
            NoContent,
            Refused);
    }

    private ActionResult Refused(IReadOnlyErrorCollection errors)
        => errors.Any(error => error.ErrorCode == ErrorCodes.NotFound)
            ? NotFound()
            : this.Problem(errors.Any(error => error.ErrorCode == ErrorCodes.ConcurrencyConflict)
                ? StatusCodes.Status412PreconditionFailed
                : StatusCodes.Status400BadRequest, errors);
}
