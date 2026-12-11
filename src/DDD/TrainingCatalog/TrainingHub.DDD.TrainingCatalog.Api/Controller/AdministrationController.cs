using Microsoft.AspNetCore.Mvc;
using TrainingHub.DDD.TrainingCatalog.Application.Services.TrainerServices;
using TrainingHub.DDD.TrainingCatalog.Application.Services.TrainingServices;
using TrainingHub.Shared.Api.Contracts;
using TrainingHub.Shared.Api.Contracts.Administration;
using TrainingHub.Shared.Api.Contracts.Mappings;
using TrainingHub.Shared.Api.Contracts.Pagination;
using TrainingHub.Shared.Api.Controllers;
using TrainingHub.Shared.Api.Http;
using TrainingHub.Shared.Common.Errors;
using TrainingHub.Shared.TrainingCatalog.Api.TrainingCatalog.Http.Trainers;
using TrainingHub.Shared.TrainingCatalog.Api.TrainingCatalog.Http.Trainings;
using TrainingHub.Shared.TrainingCatalog.Application.Dtos.Trainer;
using TrainingHub.Shared.TrainingCatalog.Application.Dtos.Training;
using TrainingHub.Shared.TrainingCatalog.Domain.Aggregates.TrainerAggregate;
using TrainingHub.Shared.TrainingCatalog.Domain.Aggregates.TrainerAggregate.ValueObjects;
using TrainingHub.Shared.TrainingCatalog.Domain.Aggregates.TrainingAggregate;
using TrainingHub.Shared.TrainingCatalog.Domain.Aggregates.TrainingAggregate.ValueObjects;

namespace TrainingHub.DDD.TrainingCatalog.Api.Controller;

/// <summary>
/// The administration's four decisions, on the layered stack.
/// </summary>
/// <remarks>
/// One controller for two aggregates, because what these four actions share is the authority
/// exercised rather than the resource acted on — which is what ADR 0051 says an administrator is.
/// The sub-resources are spelled out in the routes rather than in the controller name, so
/// <c>/Administration/trainers/{id}/suspend</c> still reads as an act on a trainer.
/// <para>
/// It is the one controller of this host injecting two application services, and that follows from
/// the same grouping: the layered stack names its services after the aggregate they drive, and
/// these four decisions cross two.
/// </para>
/// </remarks>
public sealed class AdministrationController(
    ITrainerApplicationService trainerApplicationService,
    ITrainingApplicationService trainingApplicationService)
    : AdministrationControllerBase
{
    /// <summary>
    /// Lists trainers, newest first, narrowed by standing and by a term (ADR 0055).
    /// </summary>
    /// <remarks>
    /// The read this API withdrew, given back to one role. <c>/Trainer/all</c> served every
    /// trainer's name and contact address to any authenticated caller, enumerable; this serves the
    /// same columns to the role that can suspend them, one bounded page at a time.
    /// <para>
    /// The status is resolved here rather than one layer in: an unknown name has already been
    /// refused by <c>[KnownStatus]</c> at model binding, so what reaches
    /// <c>TrainerStatus.FromName</c> is a name it knows.
    /// </para>
    /// </remarks>
    /// <param name="filter">The standing and the term, from the query string.</param>
    /// <param name="pagination">The page asked for.</param>
    /// <param name="cancellationToken">Cancellation token for the asynchronous operation.</param>
    /// <returns>
    /// 200 OK with one page of trainers.
    /// 400 Bad Request when the status names nothing, the term is too long, or the page is out of range.
    /// </returns>
    [HttpGet("trainers")]
    [ProducesResponseType(typeof(PagedHttpResponse<AdministrationTrainerHttpResponse>), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status400BadRequest)]
    public async Task<ActionResult<PagedHttpResponse<AdministrationTrainerHttpResponse>>> GetTrainersAsync(
        [FromQuery] AdministrationTrainerFilterHttpRequest? filter,
        [FromQuery] PaginationHttpRequest? pagination,
        CancellationToken cancellationToken = default)
    {
        var request = new AdministrationTrainerRequest
        {
            Status = string.IsNullOrWhiteSpace(filter?.Status) ? null : TrainerStatus.FromName(filter.Status),
            Search = filter?.Search
        };

        var page = await trainerApplicationService.GetAdministeredPageAsync(
            request, pagination.ToPageRequest(), cancellationToken);

        return Ok(page.ToHttp(trainers => trainers.ToHttp()));
    }

    /// <summary>
    /// Lists trainings across every trainer, newest first, narrowed by state and by a term
    /// (ADR 0055).
    /// </summary>
    /// <remarks>
    /// Asking for <c>Withheld</c> is what this exists for: nothing else in this API can find what
    /// the administration has taken down.
    /// </remarks>
    /// <param name="filter">The state and the term, from the query string.</param>
    /// <param name="pagination">The page asked for.</param>
    /// <param name="cancellationToken">Cancellation token for the asynchronous operation.</param>
    /// <returns>
    /// 200 OK with one page of trainings.
    /// 400 Bad Request when the status names nothing, the term is too long, or the page is out of range.
    /// </returns>
    [HttpGet("trainings")]
    [ProducesResponseType(typeof(PagedHttpResponse<AdministrationTrainingHttpResponse>), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status400BadRequest)]
    public async Task<ActionResult<PagedHttpResponse<AdministrationTrainingHttpResponse>>> GetTrainingsAsync(
        [FromQuery] AdministrationTrainingFilterHttpRequest? filter,
        [FromQuery] PaginationHttpRequest? pagination,
        CancellationToken cancellationToken = default)
    {
        var request = new AdministrationTrainingRequest
        {
            Status = string.IsNullOrWhiteSpace(filter?.Status) ? null : TrainingStatus.FromName(filter.Status),
            Search = filter?.Search
        };

        var page = await trainingApplicationService.GetAdministeredPageAsync(
            request, pagination.ToPageRequest(), cancellationToken);

        return Ok(page.ToHttp(trainings => trainings.ToHttp()));
    }

    /// <summary>
    /// Places a trainer under sanction: their catalog leaves public view and cannot grow.
    /// </summary>
    /// <param name="trainerId">The trainer the route names.</param>
    /// <param name="request">The body carrying the reason.</param>
    /// <param name="cancellationToken">Cancellation token for the asynchronous operation.</param>
    /// <returns>
    /// 204 No Content when the trainer is under sanction.
    /// 400 Bad Request when the reason is empty or too long.
    /// 404 Not Found when no such trainer exists.
    /// 409 Conflict when the trainer was already suspended.
    /// </returns>
    [HttpPost("trainers/{trainerId:guid}/suspend")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status400BadRequest)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status404NotFound)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status409Conflict)]
    public async Task<ActionResult> SuspendTrainerAsync(
        [NotEmptyIdentifier] Guid trainerId,
        [FromBody] SuspendTrainerHttpRequest request,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);

        var result = await trainerApplicationService.SuspendAsync(trainerId, request.Reason, cancellationToken);

        return result.Match<ActionResult>(
            NoContent,
            errors => errors.Any(e => e.ErrorCode == ErrorCodes.NotFound)
                ? NotFound()
                : errors.Any(e => e.ErrorCode == TrainerErrorCodes.AlreadySuspended)
                    ? this.Problem(StatusCodes.Status409Conflict, errors)
                    : this.Problem(StatusCodes.Status400BadRequest, errors));
    }

    /// <summary>
    /// Lifts a trainer's sanction: their catalog returns exactly as they left it.
    /// </summary>
    /// <param name="trainerId">The trainer the route names.</param>
    /// <param name="cancellationToken">Cancellation token for the asynchronous operation.</param>
    /// <returns>
    /// 204 No Content when the sanction is lifted.
    /// 400 Bad Request on validation errors.
    /// 404 Not Found when no such trainer exists.
    /// 409 Conflict when the trainer was not under sanction.
    /// </returns>
    [HttpPost("trainers/{trainerId:guid}/reinstate")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status400BadRequest)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status404NotFound)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status409Conflict)]
    public async Task<ActionResult> ReinstateTrainerAsync(
        [NotEmptyIdentifier] Guid trainerId,
        CancellationToken cancellationToken = default)
    {
        var result = await trainerApplicationService.ReinstateAsync(trainerId, cancellationToken);

        return result.Match<ActionResult>(
            NoContent,
            errors => errors.Any(e => e.ErrorCode == ErrorCodes.NotFound)
                ? NotFound()
                : errors.Any(e => e.ErrorCode == TrainerErrorCodes.NotSuspended)
                    ? this.Problem(StatusCodes.Status409Conflict, errors)
                    : this.Problem(StatusCodes.Status400BadRequest, errors));
    }

    /// <summary>
    /// Takes a training out of public view, where its owner cannot put it back (ADR 0052).
    /// </summary>
    /// <param name="trainingId">The training the route names.</param>
    /// <param name="request">The body carrying the reason.</param>
    /// <param name="cancellationToken">Cancellation token for the asynchronous operation.</param>
    /// <returns>
    /// 204 No Content when the training is withheld.
    /// 400 Bad Request when the reason is empty or too long.
    /// 404 Not Found when no such training exists.
    /// 409 Conflict when the training was already withheld.
    /// </returns>
    [HttpPost("trainings/{trainingId:guid}/withhold")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status400BadRequest)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status404NotFound)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status409Conflict)]
    public async Task<ActionResult> WithholdTrainingAsync(
        [NotEmptyIdentifier] Guid trainingId,
        [FromBody] WithholdTrainingHttpRequest request,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);

        var result = await trainingApplicationService.WithholdAsync(trainingId, request.Reason, cancellationToken);

        return result.Match<ActionResult>(
            NoContent,
            errors => errors.Any(e => e.ErrorCode == ErrorCodes.NotFound)
                ? NotFound()
                : errors.Any(e => e.ErrorCode == TrainingErrorCodes.AlreadyWithheld)
                    ? this.Problem(StatusCodes.Status409Conflict, errors)
                    : this.Problem(StatusCodes.Status400BadRequest, errors));
    }

    /// <summary>
    /// Lifts the interdiction on a withheld training, which lands on unpublished (ADR 0052).
    /// </summary>
    /// <param name="trainingId">The training the route names.</param>
    /// <param name="cancellationToken">Cancellation token for the asynchronous operation.</param>
    /// <returns>
    /// 204 No Content when the interdiction is lifted.
    /// 400 Bad Request on validation errors.
    /// 404 Not Found when no such training exists.
    /// 409 Conflict when the training was not withheld.
    /// </returns>
    [HttpPost("trainings/{trainingId:guid}/release")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status400BadRequest)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status404NotFound)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status409Conflict)]
    public async Task<ActionResult> ReleaseTrainingAsync(
        [NotEmptyIdentifier] Guid trainingId,
        CancellationToken cancellationToken = default)
    {
        var result = await trainingApplicationService.ReleaseAsync(trainingId, cancellationToken);

        return result.Match<ActionResult>(
            NoContent,
            errors => errors.Any(e => e.ErrorCode == ErrorCodes.NotFound)
                ? NotFound()
                : errors.Any(e => e.ErrorCode == TrainingErrorCodes.NotWithheld)
                    ? this.Problem(StatusCodes.Status409Conflict, errors)
                    : this.Problem(StatusCodes.Status400BadRequest, errors));
    }
}
