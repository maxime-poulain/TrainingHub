using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using TrainingHub.DDDWithCqrs.Scheduling.Api.Mappings;
using TrainingHub.Shared.Api.Authorization;
using TrainingHub.Shared.Api.Contracts;
using TrainingHub.Shared.Api.Contracts.Mappings;
using TrainingHub.Shared.Api.Contracts.Pagination;
using TrainingHub.Shared.Api.Controllers;
using TrainingHub.Shared.Api.Http;
using TrainingHub.Shared.Common.Errors;
using TrainingHub.Shared.Common.Results;
using TrainingHub.Shared.CQS;
using TrainingHub.Shared.Scheduling.Api.Contracts.Attendance;
using TrainingHub.Shared.Scheduling.Api.Contracts.Mappings;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.AttendanceSheetAggregate;

namespace TrainingHub.DDDWithCqrs.Scheduling.Api.Controller;

/// <summary>
/// The attendance sheet a trainer takes for one day of their own session (ADR 0145).
/// </summary>
/// <remarks>
/// <see cref="ApiControllerBase"/> carries the trainer policy, and each write adds
/// <see cref="ActiveTrainerPolicy"/>: a suspended trainer keeps the read and loses the writes
/// (ADR 0053). Whose session it is is part of each use case: a session that is somebody else's, an
/// occurrence it does not have and a sheet nobody opened all answer 404 (ADR 0122).
/// </remarks>
/// <param name="commandDispatcher">Carries the commands to their handlers.</param>
/// <param name="queryDispatcher">Carries the queries to their handlers.</param>
public sealed class AttendanceController(ICommandDispatcher commandDispatcher, IQueryDispatcher queryDispatcher)
    : ApiControllerBase
{
    /// <summary>
    /// Opens the sheet of one day of one of the caller's sessions, for the caller to take.
    /// </summary>
    /// <remarks>
    /// Idempotent: opening a sheet that is open answers the same 204. The day must have started.
    /// </remarks>
    /// <param name="trainingSessionId">The session the route names.</param>
    /// <param name="trainingOccurrenceId">The occurrence the route names.</param>
    /// <param name="cancellationToken">Cancellation token for the asynchronous operation.</param>
    /// <returns>
    /// 204 No Content when the sheet is open.
    /// 400 Bad Request when the day has not started, the session was never held that day,
    /// or the trainer requests a new sheet after cancellation.
    /// 403 Forbidden when the caller is suspended.
    /// 404 Not Found when the caller has no such session, or it no such occurrence.
    /// </returns>
    [Authorize(Policy = ActiveTrainerPolicy.Name)]
    [HttpPut("{trainingSessionId:guid}/occurrences/{trainingOccurrenceId:guid}")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status400BadRequest)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status404NotFound)]
    public async Task<ActionResult> OpenAttendanceSheetAsync(
        [NotEmptyIdentifier] Guid trainingSessionId,
        [NotEmptyIdentifier] Guid trainingOccurrenceId,
        CancellationToken cancellationToken = default)
        => Acted(await commandDispatcher.DispatchAsync(
            HttpToApplicationMappings.ToOpenAttendanceSheetCommand(trainingSessionId, trainingOccurrenceId), cancellationToken));

    /// <summary>
    /// Reads the sheet of one day of one of the caller's sessions.
    /// </summary>
    /// <param name="trainingSessionId">The session the route names.</param>
    /// <param name="trainingOccurrenceId">The occurrence the route names.</param>
    /// <param name="cancellationToken">Cancellation token for the asynchronous operation.</param>
    /// <returns>
    /// 200 OK with the sheet: who held a seat that day, the mark of each, and the outcome of the
    /// day once there is one.
    /// 404 Not Found when the caller has no sheet for that day, whether it is open yet or not.
    /// </returns>
    [HttpGet("{trainingSessionId:guid}/occurrences/{trainingOccurrenceId:guid}")]
    [ProducesResponseType(typeof(AttendanceSheetHttpResponse), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status404NotFound)]
    public async Task<ActionResult> GetAttendanceSheetAsync(
        [NotEmptyIdentifier] Guid trainingSessionId,
        [NotEmptyIdentifier] Guid trainingOccurrenceId,
        CancellationToken cancellationToken = default)
    {
        var sheet = await queryDispatcher.DispatchAsync(
            HttpToApplicationMappings.ToGetAttendanceSheetByTrainingOccurrenceIdQuery(trainingSessionId, trainingOccurrenceId),
            cancellationToken);

        return sheet is null ? NotFound() : Ok(sheet.ToHttp());
    }

    /// <summary>
    /// Takes, or takes again, the mark of one participant.
    /// </summary>
    /// <param name="trainingSessionId">The session the route names.</param>
    /// <param name="trainingOccurrenceId">The occurrence the route names.</param>
    /// <param name="enrollmentId">The enrollment the route names.</param>
    /// <param name="request">The mark.</param>
    /// <param name="cancellationToken">Cancellation token for the asynchronous operation.</param>
    /// <returns>
    /// 204 No Content when the mark is taken.
    /// 400 Bad Request on an unknown mark, a participant who held no seat that day, or a day that
    /// has not started or no longer accepts attendance changes.
    /// 403 Forbidden when the caller is suspended.
    /// 404 Not Found when the caller has no open sheet for that day.
    /// 409 Conflict when another request changed the sheet first.
    /// </returns>
    [Authorize(Policy = ActiveTrainerPolicy.Name)]
    [HttpPut("{trainingSessionId:guid}/occurrences/{trainingOccurrenceId:guid}/marks/{enrollmentId:guid}")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status400BadRequest)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status404NotFound)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status409Conflict)]
    public async Task<ActionResult> RecordAttendanceMarkAsync(
        [NotEmptyIdentifier] Guid trainingSessionId,
        [NotEmptyIdentifier] Guid trainingOccurrenceId,
        [NotEmptyIdentifier] Guid enrollmentId,
        [FromBody] RecordAttendanceMarkHttpRequest request,
        CancellationToken cancellationToken = default)
        => Acted(await commandDispatcher.DispatchAsync(
            request.ToCommand(trainingSessionId, trainingOccurrenceId, enrollmentId), cancellationToken));

    /// <summary>Append an observation about a marked participant without assigning a grade.</summary>
    [Authorize(Policy = ActiveTrainerPolicy.Name)]
    [HttpPut("{trainingSessionId:guid}/occurrences/{trainingOccurrenceId:guid}/observations/{enrollmentId:guid}")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status400BadRequest)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status404NotFound)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status409Conflict)]
    public async Task<ActionResult> RecordAttendanceObservationAsync(
        [NotEmptyIdentifier] Guid trainingSessionId,
        [NotEmptyIdentifier] Guid trainingOccurrenceId,
        [NotEmptyIdentifier] Guid enrollmentId,
        [FromBody] RecordAttendanceObservationHttpRequest request,
        CancellationToken cancellationToken = default)
        => Acted(await commandDispatcher.DispatchAsync(
            request.ToCommand(trainingSessionId, trainingOccurrenceId, enrollmentId), cancellationToken));

    /// <summary>Read eligible participants, their latest assessments and their session averages.</summary>
    [HttpGet("{trainingSessionId:guid}/evaluations")]
    [ProducesResponseType(typeof(SessionEvaluationsHttpResponse), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status404NotFound)]
    public async Task<ActionResult> GetSessionEvaluationsAsync(
        [NotEmptyIdentifier] Guid trainingSessionId, CancellationToken cancellationToken = default)
    {
        var register = await queryDispatcher.DispatchAsync(
            HttpToApplicationMappings.ToGetEvaluationsByTrainingSessionIdQuery(trainingSessionId), cancellationToken);
        return register is null ? NotFound() : Ok(register.ToHttp());
    }

    /// <summary>Evaluate one participant on one occurrence.</summary>
    [Authorize(Policy = ActiveTrainerPolicy.Name)]
    [HttpPut("{trainingSessionId:guid}/occurrences/{trainingOccurrenceId:guid}/evaluations/{enrollmentId:guid}")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status400BadRequest)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status404NotFound)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status409Conflict)]
    public async Task<ActionResult> EvaluateParticipantAsync(
        [NotEmptyIdentifier] Guid trainingSessionId,
        [NotEmptyIdentifier] Guid trainingOccurrenceId,
        [NotEmptyIdentifier] Guid enrollmentId,
        [FromBody] EvaluateParticipantHttpRequest request,
        CancellationToken cancellationToken = default)
        => Acted(await commandDispatcher.DispatchAsync(
            request.ToCommand(trainingSessionId, trainingOccurrenceId, enrollmentId), cancellationToken));

    /// <summary>
    /// Closes the sheet, which attests that the day was given.
    /// </summary>
    /// <param name="trainingSessionId">The session the route names.</param>
    /// <param name="trainingOccurrenceId">The occurrence the route names.</param>
    /// <param name="cancellationToken">Cancellation token for the asynchronous operation.</param>
    /// <returns>
    /// 204 No Content when the day is attested.
    /// 400 Bad Request when the day has not ended.
    /// 403 Forbidden when the caller is suspended.
    /// 404 Not Found when the caller has no open sheet for that day.
    /// 409 Conflict when the day already has its outcome, or another request changed the sheet first.
    /// </returns>
    [Authorize(Policy = ActiveTrainerPolicy.Name)]
    [HttpPost("{trainingSessionId:guid}/occurrences/{trainingOccurrenceId:guid}/close")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status400BadRequest)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status404NotFound)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status409Conflict)]
    public async Task<ActionResult> CloseAttendanceSheetAsync(
        [NotEmptyIdentifier] Guid trainingSessionId,
        [NotEmptyIdentifier] Guid trainingOccurrenceId,
        CancellationToken cancellationToken = default)
        => Acted(await commandDispatcher.DispatchAsync(
            HttpToApplicationMappings.ToCloseAttendanceSheetCommand(trainingSessionId, trainingOccurrenceId), cancellationToken));

    /// <summary>
    /// Declares that the day was not given.
    /// </summary>
    /// <param name="trainingSessionId">The session the route names.</param>
    /// <param name="trainingOccurrenceId">The occurrence the route names.</param>
    /// <param name="request">Why, and what the trainer adds.</param>
    /// <param name="cancellationToken">Cancellation token for the asynchronous operation.</param>
    /// <returns>
    /// 204 No Content when the day is declared not given.
    /// 400 Bad Request on an unknown cause, a note blank or too long, or a day that has not ended.
    /// 403 Forbidden when the caller is suspended.
    /// 404 Not Found when the caller has no open sheet for that day.
    /// 409 Conflict when the day already has its outcome, or another request changed the sheet first.
    /// </returns>
    [Authorize(Policy = ActiveTrainerPolicy.Name)]
    [HttpPost("{trainingSessionId:guid}/occurrences/{trainingOccurrenceId:guid}/not-given")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status400BadRequest)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status404NotFound)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status409Conflict)]
    public async Task<ActionResult> DeclareDayNotGivenAsync(
        [NotEmptyIdentifier] Guid trainingSessionId,
        [NotEmptyIdentifier] Guid trainingOccurrenceId,
        [FromBody] DeclareDayNotGivenHttpRequest request,
        CancellationToken cancellationToken = default)
        => Acted(await commandDispatcher.DispatchAsync(
            request.ToCommand(trainingSessionId, trainingOccurrenceId), cancellationToken));

    /// <summary>Declare teaching minutes after an interruption without changing the outcome.</summary>
    [Authorize(Policy = ActiveTrainerPolicy.Name)]
    [HttpPost("{trainingSessionId:guid}/occurrences/{trainingOccurrenceId:guid}/taught-minutes")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status400BadRequest)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status404NotFound)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status409Conflict)]
    public async Task<ActionResult> DeclareTaughtMinutesAsync(
        [NotEmptyIdentifier] Guid trainingSessionId,
        [NotEmptyIdentifier] Guid trainingOccurrenceId,
        [FromBody] DeclareTaughtMinutesHttpRequest request,
        CancellationToken cancellationToken = default)
        => Acted(await commandDispatcher.DispatchAsync(
            request.ToCommand(trainingSessionId, trainingOccurrenceId), cancellationToken));

    // No content, or the status the refusal deserves. A day that already has its outcome, or a
    // sheet another request changed first, is a conflict; a sheet the caller has none of is not found.
    private ActionResult Acted(Result result)
        => result.Match<ActionResult>(
            NoContent,
            errors => errors.Any(error => error.ErrorCode == ErrorCodes.NotFound) ? NotFound()
                : errors.Any(error => error.ErrorCode == AttendanceSheetErrorCodes.AlreadyHasOutcome
                                      || error.ErrorCode == AttendanceSheetErrorCodes.TeachingAlreadyRecorded
                                      || error.ErrorCode == ErrorCodes.ConcurrencyConflict)
                    ? this.Problem(StatusCodes.Status409Conflict, errors)
                    : this.Problem(StatusCodes.Status400BadRequest, errors));

    /// <summary>Read advance warnings without revealing requests for justification or their decisions.</summary>
    [HttpGet("{trainingSessionId:guid}/occurrences/{trainingOccurrenceId:guid}/absences")]
    [ProducesResponseType(typeof(PagedHttpResponse<AbsenceReportHttpResponse>), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status400BadRequest)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status404NotFound)]
    public async Task<ActionResult<PagedHttpResponse<AbsenceReportHttpResponse>>> GetAbsenceReportsAsync(
        [NotEmptyIdentifier] Guid trainingSessionId,
        [NotEmptyIdentifier] Guid trainingOccurrenceId,
        [FromQuery] PaginationHttpRequest? pagination,
        CancellationToken cancellationToken = default)
    {
        var reports = await queryDispatcher.DispatchAsync(
            HttpToApplicationMappings.ToAbsenceReportsQuery(trainingSessionId, trainingOccurrenceId, pagination), cancellationToken);
        return reports is null ? NotFound() : Ok(reports.ToHttp(items => items.Select(item => item.ToHttp()).ToList()));
    }

    /// <summary>Record times for one participant.</summary>
    [Authorize(Policy = ActiveTrainerPolicy.Name)]
    [HttpPut("{trainingSessionId:guid}/occurrences/{trainingOccurrenceId:guid}/times/{enrollmentId:guid}")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status400BadRequest)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status404NotFound)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status409Conflict)]
    public async Task<ActionResult> RecordAttendanceTimeAsync(
        [NotEmptyIdentifier] Guid trainingSessionId,
        [NotEmptyIdentifier] Guid trainingOccurrenceId,
        [NotEmptyIdentifier] Guid enrollmentId,
        [FromBody] AttendanceTimeHttpRequest request,
        CancellationToken cancellationToken = default)
        => Acted(await commandDispatcher.DispatchAsync(
            request.ToCommand(trainingSessionId, trainingOccurrenceId, enrollmentId), cancellationToken));
}
