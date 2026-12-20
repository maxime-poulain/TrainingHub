using System.ComponentModel.DataAnnotations;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using TrainingHub.DDDWithCqrs.Scheduling.Api.Mappings;
using TrainingHub.Shared.CQS;
using TrainingHub.Shared.Api.Http;
using TrainingHub.Shared.Common.Errors;
using TrainingHub.Shared.Common.Results;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.EnrollmentAggregate;
using TrainingHub.Shared.Api.Contracts;
using TrainingHub.Shared.Api.Contracts.Mappings;
using TrainingHub.Shared.Api.Contracts.Pagination;
using TrainingHub.Shared.Api.Controllers;
using TrainingHub.Shared.Scheduling.Api.Contracts.Enrollments;
using TrainingHub.Shared.Scheduling.Api.Contracts.Mappings;

namespace TrainingHub.DDDWithCqrs.Scheduling.Api.Controller;

/// <summary>Review one participant's enrollments without access to the whole roster.</summary>
[Route("Administration/enrollments")]
[ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
public sealed class EnrollmentAdministrationController(
    ICommandDispatcher commandDispatcher, IQueryDispatcher queryDispatcher)
    : AdministrationControllerBase
{
    /// <summary>Find participants with a retained enrollment by exact first and last name.</summary>
    [HttpGet("participants")]
    [ProducesResponseType(typeof(PagedHttpResponse<EnrolledParticipantHttpResponse>), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status400BadRequest)]
    public async Task<ActionResult<PagedHttpResponse<EnrolledParticipantHttpResponse>>> SearchParticipantsForExclusionAsync(
        [FromQuery, Required, StringLength(50)] string firstname,
        [FromQuery, Required, StringLength(50)] string lastname,
        [FromQuery] PaginationHttpRequest? pagination,
        CancellationToken cancellationToken = default)
    {
        var page = await queryDispatcher.DispatchAsync(
            HttpToApplicationMappings.ToEnrolledParticipantsQuery(firstname, lastname, pagination), cancellationToken);
        return Ok(page.ToHttp(items => items.ToHttp()));
    }

    /// <summary>List one selected participant's sessions and reprimands.</summary>
    [HttpGet("participants/{participantId:guid}/sessions")]
    [ProducesResponseType(typeof(PagedHttpResponse<DisciplineCaseHttpResponse>), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status400BadRequest)]
    public async Task<ActionResult<PagedHttpResponse<DisciplineCaseHttpResponse>>> GetDisciplineCasesAsync(
        [NotEmptyIdentifier] Guid participantId,
        [FromQuery] PaginationHttpRequest? pagination,
        CancellationToken cancellationToken = default)
    {
        var page = await queryDispatcher.DispatchAsync(
            HttpToApplicationMappings.ToDisciplineCasesQuery(participantId, pagination), cancellationToken);
        return Ok(page.ToHttp(items => items.Select(item => item.ToHttp()).ToList()));
    }

    /// <summary>Record a reprimand without ending the enrollment.</summary>
    [HttpPost("sessions/{trainingSessionId:guid}/{enrollmentId:guid}/reprimands")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status400BadRequest)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status404NotFound)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status409Conflict)]
    public async Task<ActionResult> RecordReprimandAsAdministratorAsync(
        [NotEmptyIdentifier] Guid trainingSessionId,
        [NotEmptyIdentifier] Guid enrollmentId,
        [FromBody] RecordReprimandHttpRequest request,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);

        return Acted(
            await commandDispatcher.DispatchAsync(
                request.ToRecordReprimandCommand(trainingSessionId, enrollmentId), cancellationToken),
            EnrollmentErrorCodes.NotActive);
    }

    /// <summary>Record a meeting, signature or refusal.</summary>
    [HttpPost("sessions/{trainingSessionId:guid}/{enrollmentId:guid}/document")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status400BadRequest)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status404NotFound)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status409Conflict)]
    public async Task<ActionResult> RecordExclusionDocumentAsAdministratorAsync(
        [NotEmptyIdentifier] Guid trainingSessionId,
        [NotEmptyIdentifier] Guid enrollmentId,
        [FromBody] ExclusionDocumentHttpRequest request,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);

        return Acted(
            await commandDispatcher.DispatchAsync(
                request.ToRecordExclusionDocumentCommand(trainingSessionId, enrollmentId), cancellationToken),
            EnrollmentErrorCodes.NotExcluded);
    }

    /// <summary>Correct a reprimand as an administrator.</summary>
    [HttpPost("sessions/{trainingSessionId:guid}/{enrollmentId:guid}/reprimands/correct")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status400BadRequest)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status404NotFound)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status409Conflict)]
    public async Task<ActionResult> CorrectReprimandAsync(
        [NotEmptyIdentifier] Guid trainingSessionId,
        [NotEmptyIdentifier] Guid enrollmentId,
        [FromBody] CorrectReprimandHttpRequest request,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);

        return Acted(
            await commandDispatcher.DispatchAsync(
                request.ToCorrectReprimandCommand(trainingSessionId, enrollmentId), cancellationToken),
            EnrollmentErrorCodes.NotActive);
    }

    /// <summary>Correct an exclusion as an administrator.</summary>
    [HttpPost("sessions/{trainingSessionId:guid}/{enrollmentId:guid}/reinstate")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status400BadRequest)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status404NotFound)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status409Conflict)]
    public async Task<ActionResult> ReinstateEnrollmentAsync(
        [NotEmptyIdentifier] Guid trainingSessionId,
        [NotEmptyIdentifier] Guid enrollmentId,
        [FromBody] DisciplineCorrectionHttpRequest request,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);

        return Acted(
            await commandDispatcher.DispatchAsync(
                request.ToReinstateEnrollmentCommand(trainingSessionId, enrollmentId), cancellationToken),
            EnrollmentErrorCodes.NotExcluded);
    }

    /// <summary>Exclude a participant from a session in progress.</summary>
    [HttpPost("sessions/{trainingSessionId:guid}/{enrollmentId:guid}/exclude")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status400BadRequest)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status404NotFound)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status409Conflict)]
    public async Task<ActionResult> ExcludeEnrollmentAsAdministratorAsync(
        [NotEmptyIdentifier] Guid trainingSessionId,
        [NotEmptyIdentifier] Guid enrollmentId,
        [FromBody] ExcludeEnrollmentHttpRequest request,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);

        return Acted(
            await commandDispatcher.DispatchAsync(
                request.ToExcludeEnrollmentCommand(trainingSessionId, enrollmentId), cancellationToken),
            EnrollmentErrorCodes.NotActive);
    }

    private ActionResult Acted(Result result, ErrorCode conflict) =>
        result.Match<ActionResult>(
            NoContent,
            errors => errors.Any(error => error.ErrorCode == ErrorCodes.NotFound)
                ? NotFound()
                : this.Problem(errors.Any(error => error.ErrorCode == ErrorCodes.ConcurrencyConflict || error.ErrorCode == conflict)
                    ? StatusCodes.Status409Conflict
                    : StatusCodes.Status400BadRequest, errors));
}
