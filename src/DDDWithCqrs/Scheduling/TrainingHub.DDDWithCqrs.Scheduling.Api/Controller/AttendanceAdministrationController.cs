using System.ComponentModel.DataAnnotations;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using TrainingHub.DDDWithCqrs.Scheduling.Api.Mappings;
using TrainingHub.Shared.CQS;
using TrainingHub.Shared.Api.Contracts;
using TrainingHub.Shared.Api.Contracts.Mappings;
using TrainingHub.Shared.Api.Contracts.Pagination;
using TrainingHub.Shared.Api.Controllers;
using TrainingHub.Shared.Api.Http;
using TrainingHub.Shared.Common.Errors;
using TrainingHub.Shared.Common.Results;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.AttendanceSheetAggregate;
using TrainingHub.Shared.Scheduling.Api.Contracts.Attendance;
using TrainingHub.Shared.Scheduling.Api.Contracts.Mappings;

namespace TrainingHub.DDDWithCqrs.Scheduling.Api.Controller;

/// <summary>Resolve one participant and correct a recorded mark without exposing the roster.</summary>
[Route("Administration/attendance")]
public sealed class AttendanceAdministrationController(
    ICommandDispatcher commandDispatcher, IQueryDispatcher queryDispatcher)
    : AdministrationControllerBase
{
    /// <summary>Find participants with recorded attendance by first and last name.</summary>
    [HttpGet("participants")]
    [ProducesResponseType(typeof(PagedHttpResponse<AttendanceParticipantHttpResponse>), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status400BadRequest)]
    public async Task<ActionResult<PagedHttpResponse<AttendanceParticipantHttpResponse>>> SearchParticipantsAsync(
        [FromQuery, Required, StringLength(50)] string firstname,
        [FromQuery, Required, StringLength(50)] string lastname,
        [FromQuery] PaginationHttpRequest? pagination,
        CancellationToken cancellationToken = default)
    {
        var page = await queryDispatcher.DispatchAsync(
            HttpToApplicationMappings.ToAttendanceParticipantsQuery(firstname, lastname, pagination), cancellationToken);
        return Ok(page.ToHttp(items => items.ToHttp()));
    }

    /// <summary>Read the selected participant's marks without grades, reasons or observations.</summary>
    [HttpGet("participants/{participantId:guid}/marks")]
    [ProducesResponseType(typeof(PagedHttpResponse<ParticipantMarkHttpResponse>), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status400BadRequest)]
    public async Task<ActionResult<PagedHttpResponse<ParticipantMarkHttpResponse>>> GetParticipantMarksAsync(
        [NotEmptyIdentifier] Guid participantId,
        [FromQuery] PaginationHttpRequest? pagination,
        CancellationToken cancellationToken = default)
    {
        var page = await queryDispatcher.DispatchAsync(
            HttpToApplicationMappings.ToParticipantMarksQuery(participantId, pagination), cancellationToken);
        return Ok(page.ToHttp(items => items.ToHttp()));
    }

    /// <summary>Correct a recorded mark only if it still matches the one the administrator reviewed.</summary>
    [HttpPost("occurrences/{trainingOccurrenceId:guid}/enrollments/{enrollmentId:guid}/corrections")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status400BadRequest)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status404NotFound)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status409Conflict)]
    public async Task<ActionResult> CorrectMarkAsync(
        [NotEmptyIdentifier] Guid trainingOccurrenceId,
        [NotEmptyIdentifier] Guid enrollmentId,
        [FromBody] CorrectAttendanceMarkHttpRequest request,
        CancellationToken cancellationToken = default)
    {
        var result = await commandDispatcher.DispatchAsync(
            request.ToCommand(trainingOccurrenceId, enrollmentId), cancellationToken);
        return Corrected(result);
    }

    /// <summary>Find reviewable occurrences by Brussels date, even if nobody took the roll.</summary>
    [HttpGet("teaching-times")]
    [ProducesResponseType(typeof(PagedHttpResponse<TeachingTimeHttpResponse>), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status400BadRequest)]
    public async Task<ActionResult<PagedHttpResponse<TeachingTimeHttpResponse>>> GetTeachingTimesAsync(
        [FromQuery, Required] DateOnly day, [FromQuery] PaginationHttpRequest? pagination,
        CancellationToken cancellationToken = default)
    {
        var page = await queryDispatcher.DispatchAsync(
            HttpToApplicationMappings.ToTeachingTimesQuery(day, pagination), cancellationToken);
        return Ok(page.ToHttp(items => items.ToHttp()));
    }

    /// <summary>Correct a disputed presumption or a declaration with a confidential reason.</summary>
    [HttpPost("occurrences/{trainingOccurrenceId:guid}/taught-minutes/corrections")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status400BadRequest)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status404NotFound)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status409Conflict)]
    public async Task<ActionResult> CorrectTaughtMinutesAsync(
        [NotEmptyIdentifier] Guid trainingOccurrenceId,
        [FromBody] CorrectTaughtMinutesHttpRequest request,
        CancellationToken cancellationToken = default)
    {
        var result = await commandDispatcher.DispatchAsync(
            request.ToCommand(trainingOccurrenceId), cancellationToken);
        return Corrected(result);
    }

    private ActionResult Corrected(Result result)
    {
        return result.Match<ActionResult>(
            NoContent,
            errors => errors.Any(error => error.ErrorCode == ErrorCodes.NotFound)
                ? NotFound()
                : this.Problem(errors.Any(error => error.ErrorCode == ErrorCodes.ConcurrencyConflict
                    || error.ErrorCode == AttendanceSheetErrorCodes.TeachingRecordChanged)
                    ? StatusCodes.Status409Conflict
                    : StatusCodes.Status400BadRequest, errors));
    }

    /// <summary>Read the administration's outstanding requests for justification.</summary>
    [HttpGet("absences")]
    [ProducesResponseType(typeof(PagedHttpResponse<AbsenceReportHttpResponse>), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status400BadRequest)]
    public async Task<ActionResult<PagedHttpResponse<AbsenceReportHttpResponse>>> GetPendingAbsencesAsync(
        [FromQuery] PaginationHttpRequest? pagination,
        CancellationToken cancellationToken = default)
    {
        var page = await queryDispatcher.DispatchAsync(
            HttpToApplicationMappings.ToPendingAbsencesQuery(pagination), cancellationToken);
        return Ok(page.ToHttp(items => items.Select(item => item.ToHttp()).ToList()));
    }

    /// <summary>Accept or reject a justification request without recording attendance.</summary>
    [HttpPost("sessions/{trainingSessionId:guid}/occurrences/{trainingOccurrenceId:guid}/enrollments/{enrollmentId:guid}/absence")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status400BadRequest)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status404NotFound)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status409Conflict)]
    public async Task<ActionResult> ReviewAbsenceAsync(
        [NotEmptyIdentifier] Guid trainingSessionId,
        [NotEmptyIdentifier] Guid trainingOccurrenceId,
        [NotEmptyIdentifier] Guid enrollmentId,
        [FromBody] ReviewAbsenceHttpRequest request,
        CancellationToken cancellationToken = default)
    {
        var result = await commandDispatcher.DispatchAsync(
            request.ToCommand(trainingSessionId, trainingOccurrenceId, enrollmentId), cancellationToken);
        return Corrected(result);
    }

    /// <summary>Page pending requests and missing marks.</summary>
    [HttpGet("reviews")]
    [ProducesResponseType(typeof(PagedHttpResponse<PendingReviewHttpResponse>), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status400BadRequest)]
    public async Task<ActionResult<PagedHttpResponse<PendingReviewHttpResponse>>> GetPendingReviewsAsync(
        [FromQuery] PaginationHttpRequest? pagination,
        CancellationToken cancellationToken = default)
    {
        var page = await queryDispatcher.DispatchAsync(
            HttpToApplicationMappings.ToPendingReviewsQuery(pagination), cancellationToken);
        return Ok(page.ToHttp(items => items.Select(item => item.ToHttp()).ToList()));
    }

    /// <summary>Decide a pending challenge.</summary>
    [HttpPost("occurrences/{trainingOccurrenceId:guid}/enrollments/{enrollmentId:guid}/review")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status400BadRequest)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status404NotFound)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status409Conflict)]
    public async Task<ActionResult> DecideAttendanceReviewAsync(
        [NotEmptyIdentifier] Guid enrollmentId,
        [NotEmptyIdentifier] Guid trainingOccurrenceId,
        [FromBody] DecideAttendanceReviewHttpRequest request,
        CancellationToken cancellationToken = default)
    {
        var result = await commandDispatcher.DispatchAsync(
            request.ToCommand(enrollmentId, trainingOccurrenceId), cancellationToken);
        return Corrected(result);
    }

    /// <summary>Correct one participant’s attendance times.</summary>
    [HttpPost("occurrences/{trainingOccurrenceId:guid}/enrollments/{enrollmentId:guid}/time-corrections")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status400BadRequest)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status404NotFound)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status409Conflict)]
    public async Task<ActionResult> CorrectTimeAsync(
        [NotEmptyIdentifier] Guid trainingOccurrenceId,
        [NotEmptyIdentifier] Guid enrollmentId,
        [FromBody] CorrectAttendanceTimeHttpRequest request,
        CancellationToken cancellationToken = default)
    {
        var result = await commandDispatcher.DispatchAsync(
            request.ToCommand(trainingOccurrenceId, enrollmentId), cancellationToken);
        return Corrected(result);
    }
}
