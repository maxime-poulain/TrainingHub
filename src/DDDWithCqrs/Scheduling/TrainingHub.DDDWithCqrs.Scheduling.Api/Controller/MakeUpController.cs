using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using TrainingHub.DDDWithCqrs.Scheduling.Api.Mappings;
using TrainingHub.Shared.Api.Contracts;
using TrainingHub.Shared.Api.Contracts.Mappings;
using TrainingHub.Shared.Api.Contracts.Pagination;
using TrainingHub.Shared.Api.Controllers;
using TrainingHub.Shared.CQS;
using TrainingHub.Shared.Scheduling.Api.Contracts.MakeUps;
using TrainingHub.Shared.Scheduling.Api.Contracts.Mappings;
using TrainingHub.Shared.Scheduling.Api.Http;

namespace TrainingHub.DDDWithCqrs.Scheduling.Api.Controller;

/// <summary>
/// Catching up on one missed class in another session of the same training. The participant reads their
/// make-ups on their enrollment.
/// </summary>
[ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
public sealed class MakeUpController(ICommandDispatcher commands, IQueryDispatcher queries) : MemberControllerBase
{
    /// <summary>Asks the trainer for a class that makes up for one the caller missed.</summary>
    /// <returns>
    /// 201 with the identifier of the make-up and the address of the enrollment that shows it, 400 when the
    /// class holds no absence or one nobody reported beforehand, is over ninety days old or the class wished
    /// for cannot replace it, 404 for another member's enrollment or an unknown class, 409 when the absence is
    /// made up, already has an open request or used its three proposals, or the enrollment ended.
    /// </returns>
    [HttpPost]
    [ProducesResponseType(typeof(Guid), StatusCodes.Status201Created)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status400BadRequest)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status404NotFound)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status409Conflict)]
    public async Task<ActionResult<Guid>> RequestMakeUpAsync(
        [FromBody] RequestMakeUpHttpRequest request, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);

        var command = request.ToCommand();
        var result = await commands.DispatchAsync(command, cancellationToken);

        return result.Match<ActionResult<Guid>>(
            () => CreatedAtAction("GetEnrollmentById", "Enrollment", new { enrollmentId = request.EnrollmentId }, command.MakeUpId),
            errors => this.RefusedMakeUp(errors));
    }

    /// <summary>Pages the classes the caller may wish for, soonest first. Seats are checked when the trainer proposes one.</summary>
    /// <returns>200 with the page, 404 when the class is not one of the caller's.</returns>
    [HttpGet("classes/{enrollmentId:guid}/{trainingOccurrenceId:guid}")]
    [ProducesResponseType(typeof(PagedHttpResponse<MakeUpClassHttpResponse>), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status400BadRequest)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status404NotFound)]
    public async Task<ActionResult<PagedHttpResponse<MakeUpClassHttpResponse>>> GetMakeUpClassesAsync(
        [NotEmptyIdentifier] Guid enrollmentId,
        [NotEmptyIdentifier] Guid trainingOccurrenceId,
        [FromQuery] PaginationHttpRequest pagination,
        CancellationToken cancellationToken = default)
        => await queries.DispatchAsync(
            pagination.ToMakeUpClassesQuery(enrollmentId, trainingOccurrenceId), cancellationToken) is { } page
            ? Ok(page.ToHttp(items => items.ToHttp()))
            : NotFound();

    /// <summary>Confirms the class proposed to the caller, for that date only and free of charge. Its place was held for them.</summary>
    /// <returns>
    /// 204 once the class is confirmed, 400 when it overlaps another commitment, needs a travel warning accepted or
    /// has no free seat of another kind than the one held, 404 for another member's make-up, 409 when the proposal
    /// expired, the class moved or somebody else took that other seat at the same time.
    /// </returns>
    [HttpPost("{makeUpId:guid}/confirmation")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status400BadRequest)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status404NotFound)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status409Conflict)]
    public async Task<ActionResult> ConfirmMakeUpAsync(
        [NotEmptyIdentifier] Guid makeUpId,
        [FromBody] ConfirmMakeUpHttpRequest request,
        CancellationToken cancellationToken = default)
    {
        var result = await commands.DispatchAsync(request.ToCommand(makeUpId), cancellationToken);

        return result.Match<ActionResult>(NoContent, this.RefusedMakeUp);
    }

    /// <summary>
    /// Gives a request, a proposal or a place up, until the class starts. A proposal or a place given up uses one of
    /// the three proposals of the absence, unless the trainer moved the class meanwhile or it has no date or no trainer.
    /// </summary>
    /// <returns>204, also when it was already given up, 404 for another member's make-up, 409 once it ended or the class started.</returns>
    [HttpDelete("{makeUpId:guid}")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status400BadRequest)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status404NotFound)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status409Conflict)]
    public async Task<ActionResult> CancelMakeUpAsync(
        [NotEmptyIdentifier] Guid makeUpId, CancellationToken cancellationToken = default)
    {
        var result = await commands.DispatchAsync(HttpToApplicationMappings.ToCancelMakeUpCommand(makeUpId), cancellationToken);

        return result.Match<ActionResult>(NoContent, this.RefusedMakeUp);
    }
}
