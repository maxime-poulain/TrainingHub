using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using TrainingHub.DDDWithCqrs.Scheduling.Api.Mappings;
using TrainingHub.Shared.Api.Authorization;
using TrainingHub.Shared.Api.Contracts;
using TrainingHub.Shared.Api.Controllers;
using TrainingHub.Shared.Api.Http;
using TrainingHub.Shared.Common.Errors;
using TrainingHub.Shared.CQS;
using TrainingHub.Shared.Scheduling.Api.Contracts.Mappings;
using TrainingHub.Shared.Scheduling.Api.Contracts.TrainingSessions;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.TrainerCalendarAggregate;

namespace TrainingHub.DDDWithCqrs.Scheduling.Api.Controller;

/// <summary>
/// The sessions a trainer plans for their trainings.
/// </summary>
/// <remarks>
/// The controller names no command and no query: <see cref="HttpToApplicationMappings"/> builds
/// them, and the two dispatchers carry them. A command answers a bare result, so what a creation
/// must hand back — an identifier — is minted with the command and read from it.
/// <para>
/// <see cref="ApiControllerBase"/> carries the trainer policy, and each write adds
/// <see cref="ActiveTrainerPolicy"/>: a suspended trainer keeps the read and loses the writes
/// (ADR 0053). Whose session it is is not a policy but part of each use case: a session that is
/// somebody else's is answered as not found.
/// </para>
/// </remarks>
/// <param name="commandDispatcher">Carries the commands to their handlers.</param>
/// <param name="queryDispatcher">Carries the queries to their handlers.</param>
public sealed class TrainingSessionController(
    ICommandDispatcher commandDispatcher,
    IQueryDispatcher queryDispatcher)
    : ApiControllerBase
{
    /// <summary>
    /// Starts a session for one of the caller's trainings, as a draft.
    /// </summary>
    /// <param name="request">The training the session will deliver.</param>
    /// <param name="cancellationToken">Cancellation token for the asynchronous operation.</param>
    /// <returns>
    /// 201 Created with the identifier of the session and its address.
    /// 400 Bad Request when the caller owns no such training.
    /// 403 Forbidden when the caller is suspended.
    /// </returns>
    /// <remarks>
    /// An unknown training answers 400 rather than 404: the route names nothing that is missing,
    /// the body does, and a training that is somebody else's answers the same.
    /// </remarks>
    [Authorize(Policy = ActiveTrainerPolicy.Name)]
    [HttpPost]
    [ProducesResponseType(typeof(Guid), StatusCodes.Status201Created)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status400BadRequest)]
    public async Task<ActionResult> CreateTrainingSessionAsync(
        [FromBody] CreateTrainingSessionHttpRequest request,
        CancellationToken cancellationToken = default)
    {
        var command = request.ToCommand();
        var trainingSessionId = command.TrainingSessionId;

        var result = await commandDispatcher.DispatchAsync(command, cancellationToken);

        return result.Match<ActionResult>(
            () => CreatedAtAction("GetTrainingSessionById", new { trainingSessionId }, trainingSessionId),
            errors => this.Problem(StatusCodes.Status400BadRequest, errors));
    }

    /// <summary>
    /// Retrieves one of the caller's sessions by its identifier.
    /// </summary>
    /// <param name="trainingSessionId">The session the route names.</param>
    /// <param name="cancellationToken">Cancellation token for the asynchronous operation.</param>
    /// <returns>
    /// 200 OK with the session and its occurrences, the earliest first.
    /// 404 Not Found when the caller has no such session.
    /// 400 Bad Request on validation errors.
    /// </returns>
    [HttpGet("{trainingSessionId:guid}")]
    [ProducesResponseType(typeof(TrainingSessionHttpResponse), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status400BadRequest)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status404NotFound)]
    public async Task<ActionResult> GetTrainingSessionByIdAsync(
        [NotEmptyIdentifier] Guid trainingSessionId,
        CancellationToken cancellationToken = default)
    {
        var trainingSession = await queryDispatcher.DispatchAsync(
            HttpToApplicationMappings.ToGetTrainingSessionByIdQuery(trainingSessionId), cancellationToken);

        return trainingSession is null
            ? NotFound()
            : Ok(trainingSession.ToHttp());
    }

    /// <summary>
    /// Plans an occurrence of a session, and commits its trainer to it.
    /// </summary>
    /// <param name="trainingSessionId">The session the route names.</param>
    /// <param name="request">When the occurrence takes place, in Brussels local time.</param>
    /// <param name="cancellationToken">Cancellation token for the asynchronous operation.</param>
    /// <returns>
    /// 201 Created with the identifier of the occurrence and the address of its session.
    /// 400 Bad Request when the session refuses the occurrence.
    /// 403 Forbidden when the caller is suspended.
    /// 404 Not Found when the caller has no such session.
    /// 409 Conflict when the trainer is already committed during that time, or when the session
    /// or the calendar changed while the occurrence was being planned.
    /// </returns>
    /// <remarks>
    /// The address answered is the session's: an occurrence is a part of its session and is read
    /// with it, so it has no address of its own.
    /// <para>
    /// No <c>If-Match</c>: planning an occurrence is an action on the session rather than an edit
    /// of a copy the caller read, and the contention that matters — two requests taking the same
    /// slot of one trainer — is settled by the calendar's version at the moment of the decision.
    /// </para>
    /// </remarks>
    [Authorize(Policy = ActiveTrainerPolicy.Name)]
    [HttpPost("{trainingSessionId:guid}/occurrences")]
    [ProducesResponseType(typeof(Guid), StatusCodes.Status201Created)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status400BadRequest)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status404NotFound)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status409Conflict)]
    public async Task<ActionResult> PlanTrainingOccurrenceAsync(
        [NotEmptyIdentifier] Guid trainingSessionId,
        [FromBody] PlanTrainingOccurrenceHttpRequest request,
        CancellationToken cancellationToken = default)
    {
        var command = request.ToCommand(trainingSessionId);
        var trainingOccurrenceId = command.TrainingOccurrenceId;

        var result = await commandDispatcher.DispatchAsync(command, cancellationToken);

        return result.Match<ActionResult>(
            () => CreatedAtAction("GetTrainingSessionById", new { trainingSessionId }, trainingOccurrenceId),
            errors =>
            {
                if (errors.Any(error => error.ErrorCode == ErrorCodes.NotFound))
                {
                    return NotFound();
                }

                return errors.Any(error => error.ErrorCode == TrainerCalendarErrorCodes.Overlap
                                           || error.ErrorCode == ErrorCodes.ConcurrencyConflict)
                    ? this.Problem(StatusCodes.Status409Conflict, errors)
                    : this.Problem(StatusCodes.Status400BadRequest, errors);
            });
    }
}
