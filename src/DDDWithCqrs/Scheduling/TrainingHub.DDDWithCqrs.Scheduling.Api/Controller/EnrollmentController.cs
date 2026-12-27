using System.ComponentModel.DataAnnotations;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using TrainingHub.DDDWithCqrs.Scheduling.Api.Mappings;
using TrainingHub.Shared.Api.Contracts;
using TrainingHub.Shared.Api.Contracts.Mappings;
using TrainingHub.Shared.Api.Contracts.Pagination;
using TrainingHub.Shared.Api.Controllers;
using TrainingHub.Shared.Api.Http;
using TrainingHub.Shared.Common.Errors;
using TrainingHub.Shared.Common.Results;
using TrainingHub.Shared.CQS;
using TrainingHub.Shared.Scheduling.Api.Contracts.Enrollments;
using TrainingHub.Shared.Scheduling.Api.Contracts.Feedback;
using TrainingHub.Shared.Scheduling.Api.Contracts.Mappings;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.EnrollmentAggregate;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.TrainingSessionAggregate;

namespace TrainingHub.DDDWithCqrs.Scheduling.Api.Controller;

/// <summary>
/// A member's enrollments in published sessions.
/// </summary>
/// <remarks>
/// <see cref="MemberControllerBase"/> carries the member policy: a member who offers no training
/// enrolls, and a trainer does too, in somebody else's session (ADR 0127). Whose enrollment it is is
/// part of each use case, as whose session it is is for a trainer: an enrollment that is somebody
/// else's is answered as not found.
/// <para>
/// The controller names no command and no query: <see cref="HttpToApplicationMappings"/> builds
/// them, and the enrollment's identifier is minted with the command and read from it.
/// </para>
/// </remarks>
/// <param name="commandDispatcher">Carries the commands to their handlers.</param>
/// <param name="queryDispatcher">Carries the queries to their handlers.</param>
public sealed class EnrollmentController(
    ICommandDispatcher commandDispatcher,
    IQueryDispatcher queryDispatcher)
    : MemberControllerBase
{
    /// <summary>
    /// Enrolls the caller in a published session, in the seat they ask for.
    /// </summary>
    /// <param name="request">The session and the kind of seat.</param>
    /// <param name="cancellationToken">Cancellation token for the asynchronous operation.</param>
    /// <returns>
    /// 201 Created with the identifier of the enrollment and its address.
    /// 400 Bad Request when the session is not published, takes no enrollment now, offers no such
    /// seat or none is left, is the caller's own, the caller's address is not verified, or the
    /// caller did not confirm the prerequisites the training states.
    /// 409 Conflict when the caller is already enrolled, another request took the seat first, the
    /// prerequisites are no longer the ones the caller confirmed, or a transfer no longer keeps the
    /// refund the caller expected.
    /// </returns>
    /// <remarks>
    /// A session that does not exist answers 400 rather than 404, as an unknown training does when
    /// a session is created: the route names nothing that is missing, the body does.
    /// </remarks>
    [HttpPost]
    [ProducesResponseType(typeof(Guid), StatusCodes.Status201Created)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status400BadRequest)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status409Conflict)]
    public async Task<ActionResult> EnrollInTrainingSessionAsync(
        [FromBody] EnrollInTrainingSessionHttpRequest request,
        CancellationToken cancellationToken = default)
    {
        var command = request.ToCommand();
        var enrollmentId = command.EnrollmentId;

        var result = await commandDispatcher.DispatchAsync(command, cancellationToken);

        return result.Match<ActionResult>(
            () => CreatedAtAction("GetEnrollmentById", new { enrollmentId }, enrollmentId),
            errors => errors.Any(error => error.ErrorCode == EnrollmentErrorCodes.AlreadyEnrolled
                                          || error.ErrorCode == EnrollmentErrorCodes.NotActive
                                          || error.ErrorCode == EnrollmentErrorCodes.OfferChanged
                                          || error.ErrorCode == EnrollmentErrorCodes.RefundNoLongerDue
                                          || error.ErrorCode == EnrollmentErrorCodes.PrerequisitesChanged
                                          || error.ErrorCode == ErrorCodes.ConcurrencyConflict)
                ? this.Problem(StatusCodes.Status409Conflict, errors)
                : this.Problem(StatusCodes.Status400BadRequest, errors));
    }

    /// <summary>
    /// Retrieves one of the caller's enrollments by its identifier.
    /// </summary>
    /// <param name="enrollmentId">The enrollment the route names.</param>
    /// <param name="cancellationToken">Cancellation token for the asynchronous operation.</param>
    /// <returns>
    /// 200 OK with the enrollment.
    /// 404 Not Found when the caller has no such enrollment.
    /// 400 Bad Request on validation errors.
    /// </returns>
    [HttpGet("{enrollmentId:guid}")]
    [ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
    [ProducesResponseType(typeof(EnrollmentHttpResponse), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status400BadRequest)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status404NotFound)]
    public async Task<ActionResult> GetEnrollmentByIdAsync(
        [NotEmptyIdentifier] Guid enrollmentId,
        CancellationToken cancellationToken = default)
    {
        var enrollment = await queryDispatcher.DispatchAsync(
            HttpToApplicationMappings.ToGetEnrollmentByIdQuery(enrollmentId), cancellationToken);

        return enrollment is null ? NotFound() : Ok(enrollment.ToHttp());
    }

    /// <summary>
    /// Retrieves one page of the caller's enrollments, newest first, whatever became of them.
    /// </summary>
    /// <param name="pagination">The page asked for.</param>
    /// <param name="cancellationToken">Cancellation token for the asynchronous operation.</param>
    /// <returns>
    /// 200 OK with the page.
    /// 400 Bad Request on a page or a size out of range.
    /// </returns>
    [HttpGet("mine")]
    [ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
    [ProducesResponseType(typeof(PagedHttpResponse<EnrollmentHttpResponse>), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status400BadRequest)]
    public async Task<ActionResult<PagedHttpResponse<EnrollmentHttpResponse>>> GetMineAsync(
        [FromQuery] PaginationHttpRequest pagination,
        CancellationToken cancellationToken = default)
    {
        var page = await queryDispatcher.DispatchAsync(
            pagination.ToGetEnrollmentsByCurrentParticipantQuery(), cancellationToken);

        return Ok(page.ToHttp(enrollments => enrollments.ToHttp()));
    }

    /// <summary>
    /// Changes the seat the caller holds for one occurrence of a session, from the room to the
    /// remote room or back, until forty-eight hours before that occurrence starts.
    /// </summary>
    /// <param name="enrollmentId">The enrollment the route names.</param>
    /// <param name="trainingOccurrenceId">The occurrence the route names.</param>
    /// <param name="request">The kind of seat asked for.</param>
    /// <param name="cancellationToken">Cancellation token for the asynchronous operation.</param>
    /// <returns>
    /// 204 No Content when the caller holds the seat asked for, whether it changed or was theirs
    /// already.
    /// 400 Bad Request when the session offers no such seat, every seat in the room is taken that
    /// day, the occurrence has begun or starts in less than forty-eight hours, or the session is
    /// canceled or completed.
    /// 404 Not Found when the caller has no such enrollment, or its session no such occurrence.
    /// 409 Conflict when the enrollment no longer holds a seat, the caller is on break for that
    /// occurrence, or another request changed the session first.
    /// </returns>
    /// <remarks>
    /// Not a new enrollment: the other occurrences keep their seat and the session its number of
    /// participants. Only the room has a capacity, so a change to the remote room is never refused
    /// for want of a seat (ADR 0142).
    /// </remarks>
    [HttpPut("{enrollmentId:guid}/occurrences/{trainingOccurrenceId:guid}/seat")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status400BadRequest)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status404NotFound)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status409Conflict)]
    public async Task<ActionResult> ChangeEnrollmentSeatAsync(
        [NotEmptyIdentifier] Guid enrollmentId,
        [NotEmptyIdentifier] Guid trainingOccurrenceId,
        [FromBody] ChangeEnrollmentSeatHttpRequest request,
        CancellationToken cancellationToken = default)
    {
        var result = await commandDispatcher.DispatchAsync(
            request.ToCommand(enrollmentId, trainingOccurrenceId), cancellationToken);

        return result.Match<ActionResult>(
            NoContent,
            errors => errors.Any(error => error.ErrorCode == ErrorCodes.NotFound
                                          || error.ErrorCode == TrainingSessionErrorCodes.UnknownOccurrence)
                ? NotFound()
                : errors.Any(error => error.ErrorCode == EnrollmentErrorCodes.NotActive
                                      || error.ErrorCode == EnrollmentErrorCodes.OnBreak
                                      || error.ErrorCode == ErrorCodes.ConcurrencyConflict)
                    ? this.Problem(StatusCodes.Status409Conflict, errors)
                    : this.Problem(StatusCodes.Status400BadRequest, errors));
    }

    /// <summary>Declines one class moved since the caller enrolled, keeping the enrollment and its other classes.</summary>
    /// <returns>
    /// 204 once the seat for that class is given back, 400 when there is nothing to decline or the class
    /// has started, 404 for another member's enrollment or an unknown class, 409 when its date changed
    /// since it was read or it was already declined.
    /// </returns>
    [HttpPost("{enrollmentId:guid}/occurrences/{trainingOccurrenceId:guid}/decline")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status400BadRequest)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status404NotFound)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status409Conflict)]
    public async Task<ActionResult> DeclineOccurrenceAsync(
        [NotEmptyIdentifier] Guid enrollmentId,
        [NotEmptyIdentifier] Guid trainingOccurrenceId,
        [FromBody] DeclineOccurrenceHttpRequest request,
        CancellationToken cancellationToken = default)
    {
        var result = await commandDispatcher.DispatchAsync(
            request.ToDeclineOccurrenceCommand(enrollmentId, trainingOccurrenceId), cancellationToken);

        return result.Match<ActionResult>(
            NoContent,
            errors => errors.Any(error => error.ErrorCode == ErrorCodes.NotFound
                                          || error.ErrorCode == TrainingSessionErrorCodes.UnknownOccurrence)
                ? NotFound()
                : errors.Any(error => error.ErrorCode == EnrollmentErrorCodes.NotActive
                                      || error.ErrorCode == EnrollmentErrorCodes.OccurrenceDeclined
                                      || error.ErrorCode == EnrollmentErrorCodes.ProposalChanged
                                      || error.ErrorCode == ErrorCodes.ConcurrencyConflict)
                    ? this.Problem(StatusCodes.Status409Conflict, errors)
                    : this.Problem(StatusCodes.Status400BadRequest, errors));
    }

    /// <summary>Asks for a break: the consecutive classes to miss, and the class the caller comes back for.</summary>
    /// <remarks>The seat is kept, and nothing changes until the trainer approves it.</remarks>
    /// <returns>
    /// 204 once the trainer is asked, 400 when a class has started, the break covers the first class or
    /// skips one before the return, 404 for another member's enrollment or an unknown class, 409 when a
    /// date changed since it was read, a class was declined or a break is already open.
    /// </returns>
    [HttpPost("{enrollmentId:guid}/participation-break")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status400BadRequest)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status404NotFound)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status409Conflict)]
    public async Task<ActionResult> RequestParticipationBreakAsync(
        [NotEmptyIdentifier] Guid enrollmentId,
        [FromBody] RequestParticipationBreakHttpRequest request,
        CancellationToken cancellationToken = default)
        => BreakChanged(await commandDispatcher.DispatchAsync(
            request.ToRequestParticipationBreakCommand(enrollmentId), cancellationToken));

    /// <summary>Takes back a request for a break the trainer has not answered.</summary>
    /// <returns>
    /// 204, also when it was already taken back, 400 when the session is over, 404 for another member's
    /// enrollment, 409 once it was answered.
    /// </returns>
    [HttpDelete("{enrollmentId:guid}/participation-break")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status400BadRequest)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status404NotFound)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status409Conflict)]
    public async Task<ActionResult> RetractParticipationBreakAsync(
        [NotEmptyIdentifier] Guid enrollmentId,
        CancellationToken cancellationToken = default)
        => BreakChanged(await commandDispatcher.DispatchAsync(
            HttpToApplicationMappings.ToRetractParticipationBreakCommand(enrollmentId), cancellationToken));

    /// <summary>Returns before the end of a break, for every class of it that has not begun.</summary>
    /// <returns>
    /// 204, also when no class was left to give back, 400 when the session is over, 404 for another
    /// member's enrollment, 409 when no break was approved.
    /// </returns>
    [HttpPost("{enrollmentId:guid}/participation-break/return")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status400BadRequest)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status404NotFound)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status409Conflict)]
    public async Task<ActionResult> ReturnFromParticipationBreakAsync(
        [NotEmptyIdentifier] Guid enrollmentId,
        CancellationToken cancellationToken = default)
        => BreakChanged(await commandDispatcher.DispatchAsync(
            HttpToApplicationMappings.ToReturnFromParticipationBreakCommand(enrollmentId), cancellationToken));

    private ActionResult BreakChanged(Result result)
        => result.Match<ActionResult>(
            NoContent,
            errors => errors.Any(error => error.ErrorCode == ErrorCodes.NotFound
                                          || error.ErrorCode == TrainingSessionErrorCodes.UnknownOccurrence)
                ? NotFound()
                : errors.Any(error => error.ErrorCode == EnrollmentErrorCodes.NotActive
                                      || error.ErrorCode == EnrollmentErrorCodes.OccurrenceDeclined
                                      || error.ErrorCode == EnrollmentErrorCodes.BreakAlreadyOpen
                                      || error.ErrorCode == EnrollmentErrorCodes.BreakChanged
                                      || error.ErrorCode == ErrorCodes.ConcurrencyConflict)
                    ? this.Problem(StatusCodes.Status409Conflict, errors)
                    : this.Problem(StatusCodes.Status400BadRequest, errors));

    /// <summary>Permanently leaves an ongoing session as the enrolled participant.</summary>
    /// <returns>204 on departure, 400 outside teaching, 404 for another member, 409 on a stale enrollment.</returns>
    [HttpPost("{enrollmentId:guid}/leave")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status400BadRequest)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status404NotFound)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status409Conflict)]
    public async Task<ActionResult> LeaveEnrollmentAsync(
        [NotEmptyIdentifier] Guid enrollmentId,
        CancellationToken cancellationToken = default)
    {
        var result = await commandDispatcher.DispatchAsync(
            HttpToApplicationMappings.ToLeaveEnrollmentCommand(enrollmentId), cancellationToken);

        return result.Match<ActionResult>(
            NoContent,
            errors => errors.Any(error => error.ErrorCode == ErrorCodes.NotFound) ? NotFound()
                : errors.Any(error => error.ErrorCode == EnrollmentErrorCodes.NotActive
                                      || error.ErrorCode == ErrorCodes.ConcurrencyConflict)
                    ? this.Problem(StatusCodes.Status409Conflict, errors)
                    : this.Problem(StatusCodes.Status400BadRequest, errors));
    }

    /// <summary>Reconfirms attendance for the first class schedule the participant saw.</summary>
    [HttpPost("{enrollmentId:guid}/reconfirm")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status400BadRequest)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status404NotFound)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status409Conflict)]
    public async Task<ActionResult> ReconfirmEnrollmentAsync(
        [NotEmptyIdentifier] Guid enrollmentId,
        [FromQuery, Required, NotEmptyIdentifier] Guid firstScheduleId,
        CancellationToken cancellationToken = default)
    {
        var result = await commandDispatcher.DispatchAsync(
            HttpToApplicationMappings.ToReconfirmEnrollmentCommand(enrollmentId, firstScheduleId), cancellationToken);

        return result.Match<ActionResult>(
            NoContent,
            errors => errors.Any(error => error.ErrorCode == ErrorCodes.NotFound) ? NotFound()
                : errors.Any(error => error.ErrorCode == EnrollmentErrorCodes.ReconfirmationUnavailable
                                      || error.ErrorCode == EnrollmentErrorCodes.ReconfirmationOutdated)
                    ? this.Problem(StatusCodes.Status409Conflict, errors)
                    : this.Problem(StatusCodes.Status400BadRequest, errors));
    }

    /// <summary>
    /// Withdraws the caller from a session, before its first occurrence starts.
    /// </summary>
    /// <param name="enrollmentId">The enrollment the route names.</param>
    /// <param name="refundExpected">
    /// Whether the caller read that they would be refunded, as the enrollment's
    /// <c>withdrawalRefund</c> said. Left out, nothing was promised and the withdrawal goes ahead.
    /// </param>
    /// <param name="cancellationToken">Cancellation token for the asynchronous operation.</param>
    /// <returns>
    /// 204 No Content when the seat is given back.
    /// 400 Bad Request when the session has begun, is canceled or is completed.
    /// 404 Not Found when the caller has no such enrollment, or its session no longer exists.
    /// 409 Conflict when the enrollment was already withdrawn, the refund expected is no longer due,
    /// or another request changed the session first.
    /// </returns>
    /// <remarks>
    /// The agreed price is owed back until seven days before the first class (ADR 0227). A seat
    /// given back after enrollment closed is free, but enrollment does not reopen for it, and
    /// the session's minimum is not judged a second time (ADR 0127).
    /// </remarks>
    [HttpPost("{enrollmentId:guid}/withdraw")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status400BadRequest)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status404NotFound)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status409Conflict)]
    public async Task<ActionResult> WithdrawEnrollmentAsync(
        [NotEmptyIdentifier] Guid enrollmentId,
        [FromQuery] bool refundExpected = false,
        CancellationToken cancellationToken = default)
    {
        var result = await commandDispatcher.DispatchAsync(
            HttpToApplicationMappings.ToWithdrawEnrollmentCommand(enrollmentId, refundExpected), cancellationToken);

        return result.Match<ActionResult>(
            NoContent,
            errors => errors.Any(error => error.ErrorCode == ErrorCodes.NotFound) ? NotFound()
                : errors.Any(error => error.ErrorCode == EnrollmentErrorCodes.NotActive
                                      || error.ErrorCode == EnrollmentErrorCodes.RefundNoLongerDue
                                      || error.ErrorCode == ErrorCodes.ConcurrencyConflict)
                    ? this.Problem(StatusCodes.Status409Conflict, errors)
                    : this.Problem(StatusCodes.Status400BadRequest, errors));
    }

    /// <summary>Requests a whole-session onsite place.</summary>
    [HttpPost("waiting/{trainingSessionId:guid}")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status400BadRequest)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status404NotFound)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status409Conflict)]
    public async Task<ActionResult> JoinWaitingListAsync(
        [NotEmptyIdentifier] Guid trainingSessionId,
        CancellationToken cancellationToken = default)
    {
        var command = HttpToApplicationMappings.ToJoinWaitingListCommand(trainingSessionId);
        var result = await commandDispatcher.DispatchAsync(command, cancellationToken);

        return result.Match<ActionResult>(
            NoContent,
            EnrollmentFailure);
    }

    /// <summary>Removes the caller’s request, declining any offer.</summary>
    [HttpDelete("waiting/{trainingSessionId:guid}/{waitingEntryId:guid}")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status400BadRequest)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status404NotFound)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status409Conflict)]
    public async Task<ActionResult> LeaveWaitingListAsync(
        [NotEmptyIdentifier] Guid trainingSessionId,
        [NotEmptyIdentifier] Guid waitingEntryId,
        CancellationToken cancellationToken = default)
    {
        var command = HttpToApplicationMappings.ToLeaveWaitingListCommand(trainingSessionId, waitingEntryId);
        var result = await commandDispatcher.DispatchAsync(command, cancellationToken);

        return result.Match<ActionResult>(
            NoContent,
            EnrollmentFailure);
    }

    /// <summary>Reads what the caller confirms before taking a seat in a published session that takes newcomers.</summary>
    /// <param name="trainingSessionId">The session the route names.</param>
    /// <param name="cancellationToken">Cancellation token for the asynchronous operation.</param>
    /// <returns>
    /// 200 OK with the prerequisites the training states now and the reference that confirms them,
    /// both absent when it states none.
    /// 404 Not Found when no such session is published, or when it is kept for its participants.
    /// </returns>
    [HttpGet("prerequisites/{trainingSessionId:guid}")]
    [ProducesResponseType(typeof(SessionPrerequisitesHttpResponse), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status400BadRequest)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status404NotFound)]
    public async Task<ActionResult> GetSessionPrerequisitesAsync(
        [NotEmptyIdentifier] Guid trainingSessionId,
        CancellationToken cancellationToken = default)
    {
        var prerequisites = await queryDispatcher.DispatchAsync(
            HttpToApplicationMappings.ToGetPrerequisitesByTrainingSessionIdQuery(trainingSessionId), cancellationToken);

        return prerequisites is null ? NotFound() : Ok(prerequisites.ToHttp());
    }

    /// <summary>
    /// Accepts a specific invitation for the seat it offers, once the caller confirmed the
    /// prerequisites the training states.
    /// </summary>
    [HttpPost("waiting/{trainingSessionId:guid}/{waitingEntryId:guid}/accept")]
    [ProducesResponseType(typeof(Guid), StatusCodes.Status201Created)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status400BadRequest)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status404NotFound)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status409Conflict)]
    public async Task<ActionResult> AcceptSeatOfferAsync(
        [NotEmptyIdentifier] Guid trainingSessionId,
        [NotEmptyIdentifier] Guid waitingEntryId,
        [FromHeader(Name = "X-Travel-Acknowledgment")] string? travelAcknowledgment = null,
        [FromQuery] string? offerRevision = null,
        [FromQuery] string? prerequisitesReference = null,
        CancellationToken cancellationToken = default)
    {
        var command = HttpToApplicationMappings.ToAcceptSeatOfferCommand(trainingSessionId, waitingEntryId, travelAcknowledgment, offerRevision, prerequisitesReference);
        var enrollmentId = command.EnrollmentId;
        var result = await commandDispatcher.DispatchAsync(command, cancellationToken);

        return result.Match<ActionResult>(
            () => CreatedAtAction("GetEnrollmentById", new { enrollmentId }, enrollmentId),
            EnrollmentFailure);
    }

    /// <summary>Gets the caller’s active request and deadline.</summary>
    /// <returns>
    /// 200 OK with the request, including one that keeps its priority after enrollment closed, and for
    /// twelve months from the start of a session that has begun, is over or was canceled.
    /// 404 Not Found when the caller has none, naming why no request can be made:
    /// <c>TrainingSession.EnrollmentNotOpen</c> before the opening, and <c>TrainingSession.EnrollmentClosed</c>
    /// after the close or for a session that is canceled or takes no newcomers. A draft and an unknown session name nothing.
    /// </returns>
    [HttpGet("waiting/{trainingSessionId:guid}")]
    [ProducesResponseType(typeof(WaitingEntryHttpResponse), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status400BadRequest)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status404NotFound)]
    public async Task<ActionResult> GetWaitingEntryAsync(
        [NotEmptyIdentifier] Guid trainingSessionId,
        CancellationToken cancellationToken = default)
    {
        var waitingList = await queryDispatcher.DispatchAsync(
            HttpToApplicationMappings.ToGetWaitingEntryByTrainingSessionIdQuery(trainingSessionId), cancellationToken);
        if (waitingList.Entry is { } entry)
        {
            return Ok(entry.ToHttp());
        }

        return waitingList.NoRequestBecause is { } reason
            ? this.Problem(StatusCodes.Status404NotFound, [reason])
            : NotFound();
    }

    /// <summary>Gets the seat held for the caller in a session of the training, or their oldest valid request.</summary>
    /// <param name="trainingId">The training the route names.</param>
    /// <param name="cancellationToken">Cancellation token for the asynchronous operation.</param>
    /// <returns>
    /// 200 OK with the session and the request, a held seat first.
    /// 204 No Content when the caller has no priority in this training.
    /// </returns>
    [HttpGet("priority/{trainingId:guid}")]
    [ProducesResponseType(typeof(WaitingPriorityHttpResponse), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status400BadRequest)]
    public async Task<ActionResult> GetWaitingPriorityAsync(
        [NotEmptyIdentifier] Guid trainingId,
        CancellationToken cancellationToken = default)
    {
        var priority = await queryDispatcher.DispatchAsync(
            HttpToApplicationMappings.ToGetWaitingPriorityByTrainingIdQuery(trainingId), cancellationToken);

        return priority is null ? NoContent() : Ok(priority.ToHttp());
    }

    private ActionResult EnrollmentFailure(IReadOnlyErrorCollection errors)
    {
        if (errors.Any(error => error.ErrorCode == ErrorCodes.NotFound))
        {
            return NotFound();
        }

        return errors.Any(error => error.ErrorCode == EnrollmentErrorCodes.AlreadyEnrolled
                                   || error.ErrorCode == EnrollmentErrorCodes.OfferChanged
                                   || error.ErrorCode == EnrollmentErrorCodes.OnBreak
                                   || error.ErrorCode == EnrollmentErrorCodes.PrerequisitesChanged
                                   || error.ErrorCode == ErrorCodes.ConcurrencyConflict)
            ? this.Problem(StatusCodes.Status409Conflict, errors)
            : this.Problem(StatusCodes.Status400BadRequest, errors);
    }

    /// <summary>Report the caller's advance absence declaration without changing their seat or attendance.</summary>
    [HttpPut("{enrollmentId:guid}/occurrences/{trainingOccurrenceId:guid}/absence")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status400BadRequest)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status404NotFound)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status409Conflict)]
    public async Task<ActionResult> ReportAbsenceAsync(
        [NotEmptyIdentifier] Guid enrollmentId,
        [NotEmptyIdentifier] Guid trainingOccurrenceId,
        [FromBody] ReportAbsenceHttpRequest request,
        CancellationToken cancellationToken = default)
    {
        var result = await commandDispatcher.DispatchAsync(
            request.ToCommand(enrollmentId, trainingOccurrenceId), cancellationToken);
        return result.Match<ActionResult>(NoContent, EnrollmentFailure);
    }

    /// <summary>Retract the caller's advance absence declaration without changing their seat or attendance.</summary>
    [HttpDelete("{enrollmentId:guid}/occurrences/{trainingOccurrenceId:guid}/absence")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status400BadRequest)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status404NotFound)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status409Conflict)]
    public async Task<ActionResult> RetractAbsenceAsync(
        [NotEmptyIdentifier] Guid enrollmentId,
        [NotEmptyIdentifier] Guid trainingOccurrenceId,
        CancellationToken cancellationToken = default)
    {
        var result = await commandDispatcher.DispatchAsync(
            HttpToApplicationMappings.ToRetractAbsenceCommand(enrollmentId, trainingOccurrenceId), cancellationToken);
        return result.Match<ActionResult>(NoContent, EnrollmentFailure);
    }

    /// <summary>Request review of a mark on the caller’s enrollment.</summary>
    [HttpPost("{enrollmentId:guid}/occurrences/{trainingOccurrenceId:guid}/review")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status400BadRequest)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status404NotFound)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status409Conflict)]
    public async Task<ActionResult> RequestAttendanceReviewAsync(
        [NotEmptyIdentifier] Guid enrollmentId,
        [NotEmptyIdentifier] Guid trainingOccurrenceId,
        [FromBody] RequestAttendanceReviewHttpRequest request,
        CancellationToken cancellationToken = default)
    {
        var result = await commandDispatcher.DispatchAsync(
            request.ToCommand(enrollmentId, trainingOccurrenceId), cancellationToken);
        return result.Match<ActionResult>(NoContent, EnrollmentFailure);
    }

    /// <summary>
    /// Shares the caller's practical needs for a session, in place of any they shared before.
    /// </summary>
    /// <param name="enrollmentId">The enrollment the route names.</param>
    /// <param name="request">The needs, from a closed list, and the consent that covers them.</param>
    /// <param name="cancellationToken">Cancellation token for the asynchronous operation.</param>
    /// <returns>
    /// 204 No Content once they are shared.
    /// 400 Bad Request without a need or a consent, on a need that is not offered, or when no class
    /// is left to attend.
    /// 404 Not Found when the caller has no such enrollment.
    /// 409 Conflict when the enrollment no longer holds a seat, or another request changed it first.
    /// </returns>
    [HttpPut("{enrollmentId:guid}/accommodations")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status400BadRequest)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status404NotFound)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status409Conflict)]
    public async Task<ActionResult> RequestAccommodationsAsync(
        [NotEmptyIdentifier] Guid enrollmentId,
        [FromBody] RequestAccommodationsHttpRequest request,
        CancellationToken cancellationToken = default)
    {
        var result = await commandDispatcher.DispatchAsync(request.ToCommand(enrollmentId), cancellationToken);
        return result.Match<ActionResult>(
            NoContent,
            errors => errors.Any(error => error.ErrorCode == EnrollmentErrorCodes.NotActive)
                ? this.Problem(StatusCodes.Status409Conflict, errors)
                : EnrollmentFailure(errors));
    }

    /// <summary>
    /// Deletes the practical needs the caller shared for a session. The enrollment goes on.
    /// </summary>
    /// <param name="enrollmentId">The enrollment the route names.</param>
    /// <param name="cancellationToken">Cancellation token for the asynchronous operation.</param>
    /// <returns>
    /// 204 No Content when nothing is shared any longer, also when nothing was.
    /// 404 Not Found when the caller has no such enrollment.
    /// 409 Conflict when another request changed the enrollment or its session first.
    /// </returns>
    [HttpDelete("{enrollmentId:guid}/accommodations")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status400BadRequest)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status404NotFound)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status409Conflict)]
    public async Task<ActionResult> DeleteAccommodationRequestAsync(
        [NotEmptyIdentifier] Guid enrollmentId,
        CancellationToken cancellationToken = default)
    {
        var result = await commandDispatcher.DispatchAsync(
            HttpToApplicationMappings.ToDeleteAccommodationRequestCommand(enrollmentId), cancellationToken);
        return result.Match<ActionResult>(NoContent, EnrollmentFailure);
    }

    /// <summary>
    /// Records the caller's answer to the survey of a completed session, or replaces the one they gave. Nobody else
    /// learns that it is theirs.
    /// </summary>
    /// <param name="enrollmentId">The caller's enrollment.</param>
    /// <param name="request">The review of the trainer and the one of the training.</param>
    /// <param name="cancellationToken">Cancellation token for the asynchronous operation.</param>
    /// <returns>
    /// 204 No Content when the answer was recorded.
    /// 400 Bad Request when a rating is off the scale, a comment is too long, the survey has closed or the caller
    /// attended no class.
    /// 404 Not Found when the caller has no such enrollment, or its session has no survey.
    /// 409 Conflict when another request of the caller changed the same answer at the same time.
    /// </returns>
    [HttpPut("{enrollmentId:guid}/feedback")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status400BadRequest)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status404NotFound)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status409Conflict)]
    public async Task<ActionResult> GiveFeedbackAsync(
        [NotEmptyIdentifier] Guid enrollmentId,
        [FromBody] GiveFeedbackHttpRequest request,
        CancellationToken cancellationToken = default)
    {
        var result = await commandDispatcher.DispatchAsync(
            request.ToCommand(enrollmentId), cancellationToken);
        return result.Match<ActionResult>(NoContent, EnrollmentFailure);
    }

    /// <summary>
    /// Reads back the answer the caller gave to the survey of a completed session.
    /// </summary>
    /// <param name="enrollmentId">The caller's enrollment.</param>
    /// <param name="cancellationToken">Cancellation token for the asynchronous operation.</param>
    /// <returns>
    /// 200 OK with the two reviews, and whether they may still be changed.
    /// 404 Not Found when the caller gave no answer from such an enrollment.
    /// </returns>
    [HttpGet("{enrollmentId:guid}/feedback")]
    [ProducesResponseType(typeof(FeedbackAnswerHttpResponse), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status400BadRequest)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status404NotFound)]
    public async Task<ActionResult<FeedbackAnswerHttpResponse>> GetFeedbackAsync(
        [NotEmptyIdentifier] Guid enrollmentId, CancellationToken cancellationToken = default)
    {
        var answer = await queryDispatcher.DispatchAsync(
            HttpToApplicationMappings.ToGetFeedbackAnswerByEnrollmentIdQuery(enrollmentId), cancellationToken);
        return answer is null ? NotFound() : Ok(answer.ToHttp());
    }

    /// <summary>
    /// Deletes the answer the caller gave, its stars and comments included. The survey may have closed.
    /// </summary>
    /// <param name="enrollmentId">The caller's enrollment.</param>
    /// <param name="cancellationToken">Cancellation token for the asynchronous operation.</param>
    /// <returns>
    /// 204 No Content when the answer was deleted.
    /// 404 Not Found when the caller gave no answer from such an enrollment.
    /// 409 Conflict when another request of the caller changed the same answer at the same time.
    /// </returns>
    [HttpDelete("{enrollmentId:guid}/feedback")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status400BadRequest)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status404NotFound)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status409Conflict)]
    public async Task<ActionResult> DeleteFeedbackAsync(
        [NotEmptyIdentifier] Guid enrollmentId, CancellationToken cancellationToken = default)
    {
        var result = await commandDispatcher.DispatchAsync(
            HttpToApplicationMappings.ToDeleteFeedbackCommand(enrollmentId), cancellationToken);
        return result.Match<ActionResult>(NoContent, EnrollmentFailure);
    }
}
