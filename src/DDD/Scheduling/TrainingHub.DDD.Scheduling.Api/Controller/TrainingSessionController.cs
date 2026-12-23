using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using TrainingHub.DDD.Scheduling.Api.Mappings;
using TrainingHub.DDD.Scheduling.Application.Services.TrainingSessionServices;
using TrainingHub.Shared.Api.Authorization;
using TrainingHub.Shared.Api.Contracts;
using TrainingHub.Shared.Api.Contracts.Mappings;
using TrainingHub.Shared.Api.Contracts.Pagination;
using TrainingHub.Shared.Api.Controllers;
using TrainingHub.Shared.Api.Http;
using TrainingHub.Shared.Common.Errors;
using TrainingHub.Shared.Common.Results;
using TrainingHub.Shared.Scheduling.Api.Contracts.Enrollments;
using TrainingHub.Shared.Scheduling.Api.Contracts.Mappings;
using TrainingHub.Shared.Scheduling.Api.Contracts.TrainingSessions;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.EnrollmentAggregate;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.TrainerCalendarAggregate;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.TrainingSessionAggregate;

namespace TrainingHub.DDD.Scheduling.Api.Controller;

/// <summary>
/// The sessions a trainer plans for their trainings.
/// </summary>
/// <remarks>
/// Requests and responses are the API's own contracts; the application service's requests and
/// read models are reached through <see cref="HttpToApplicationMappings"/> and
/// <see cref="SchedulingToHttpMappings"/>.
/// <para>
/// <see cref="ApiControllerBase"/> carries the trainer policy, and each write adds
/// <see cref="ActiveTrainerPolicy"/>: a suspended trainer keeps the read and loses the writes
/// (ADR 0053). Whose session it is is not a policy but part of each use case: a session that is
/// somebody else's is answered as not found.
/// </para>
/// </remarks>
/// <param name="trainingSessionApplicationService">Application service for the session's use cases.</param>
public sealed class TrainingSessionController(ITrainingSessionApplicationService trainingSessionApplicationService)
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
        var result = await trainingSessionApplicationService.CreateAsync(
            request.ToApplicationRequest(), cancellationToken);

        return result.Match<ActionResult>(
            trainingSessionId => CreatedAtAction("GetTrainingSessionById", new { trainingSessionId }, trainingSessionId),
            errors => this.Problem(StatusCodes.Status400BadRequest, errors));
    }

    /// <summary>
    /// Retrieves one of the caller's sessions by its identifier.
    /// </summary>
    /// <param name="trainingSessionId">The session the route names.</param>
    /// <param name="cancellationToken">Cancellation token for the asynchronous operation.</param>
    /// <returns>
    /// 200 OK with the session and its occurrences, the earliest first, and its version as an
    /// <c>ETag</c> for the edits that follow.
    /// 404 Not Found when the caller has no such session.
    /// 400 Bad Request on validation errors.
    /// </returns>
    [HttpGet("{trainingSessionId:guid}")]
    [ProducesEntityTag]
    [ProducesResponseType(typeof(TrainingSessionHttpResponse), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status400BadRequest)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status404NotFound)]
    public async Task<ActionResult> GetTrainingSessionByIdAsync(
        [NotEmptyIdentifier] Guid trainingSessionId,
        CancellationToken cancellationToken = default)
    {
        var result = await trainingSessionApplicationService.GetByIdAsync(trainingSessionId, cancellationToken);

        return result.Match<ActionResult>(
            trainingSession =>
            {
                this.SetETag(trainingSession.RowVersion);
                return Ok(trainingSession.ToHttp());
            },
            errors => errors.Any(error => error.ErrorCode == ErrorCodes.NotFound)
                ? NotFound()
                : this.Problem(StatusCodes.Status400BadRequest, errors));
    }

    /// <summary>
    /// Retrieves one page of the caller's sessions of one of their trainings, newest first, whatever
    /// their status.
    /// </summary>
    /// <param name="trainingId">The training the route names.</param>
    /// <param name="pagination">The page asked for.</param>
    /// <param name="cancellationToken">Cancellation token for the asynchronous operation.</param>
    /// <returns>
    /// 200 OK with the page, each session as its own read answers it; empty for a training that is
    /// somebody else's.
    /// 400 Bad Request on a malformed identifier, or a page or a size out of range.
    /// </returns>
    /// <remarks>
    /// Where a trainer reaches the sessions they plan: from the training they deliver. A training of
    /// somebody else's answers an empty page rather than 404 — the caller's sessions of it, which
    /// are none — so the read never says whether it exists (ADR 0122).
    /// </remarks>
    [HttpGet("trainings/{trainingId:guid}")]
    [ProducesResponseType(typeof(PagedHttpResponse<TrainingSessionHttpResponse>), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status400BadRequest)]
    public async Task<ActionResult<PagedHttpResponse<TrainingSessionHttpResponse>>> GetTrainingSessionsByTrainingAsync(
        [NotEmptyIdentifier] Guid trainingId,
        [FromQuery] PaginationHttpRequest pagination,
        CancellationToken cancellationToken = default)
    {
        var page = await trainingSessionApplicationService.GetByTrainingAsync(
            trainingId, pagination.ToPageRequest(), cancellationToken);

        return Ok(page.ToHttp(sessions => sessions.ToHttp()));
    }

    /// <summary>
    /// Retrieves one page of the participants of one of the caller's sessions, newest first.
    /// </summary>
    /// <param name="trainingSessionId">The session the route names.</param>
    /// <param name="pagination">The page asked for.</param>
    /// <param name="cancellationToken">Cancellation token for the asynchronous operation.</param>
    /// <returns>
    /// 200 OK with each participant's name and seat.
    /// 404 Not Found when the caller has no such session.
    /// 400 Bad Request on validation errors, or a page or a size out of range.
    /// </returns>
    /// <remarks>
    /// Only those who hold a seat: a withdrawal leaves the roster. The names are read from the
    /// accounts when the roster is, so a participant who renames their account is read renamed,
    /// and one whose account was erased is read without a name (ADR 0127).
    /// </remarks>
    [HttpGet("{trainingSessionId:guid}/enrollments")]
    [ProducesResponseType(typeof(PagedHttpResponse<SessionParticipantHttpResponse>), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status400BadRequest)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status404NotFound)]
    public async Task<ActionResult> GetTrainingSessionParticipantsAsync(
        [NotEmptyIdentifier] Guid trainingSessionId,
        [FromQuery] PaginationHttpRequest pagination,
        CancellationToken cancellationToken = default)
    {
        var result = await trainingSessionApplicationService.GetParticipantsAsync(
            trainingSessionId, pagination.ToPageRequest(), cancellationToken);

        return result.Match<ActionResult>(
            participants => Ok(participants.ToHttp(page => page.ToHttp())),
            errors => errors.Any(error => error.ErrorCode == ErrorCodes.NotFound)
                ? NotFound()
                : this.Problem(StatusCodes.Status400BadRequest, errors));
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
        var result = await trainingSessionApplicationService.PlanOccurrenceAsync(
            trainingSessionId, request.ToApplicationRequest(), cancellationToken);

        return result.Match<ActionResult>(
            trainingOccurrenceId => CreatedAtAction("GetTrainingSessionById", new { trainingSessionId }, trainingOccurrenceId),
            PlanningFailure);
    }

    /// <summary>Previews the trainer's repeated dates without reserving them.</summary>
    [HttpGet("{trainingSessionId:guid}/occurrences/preview")]
    [ProducesResponseType(typeof(OccurrencePreviewHttpResponse), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status400BadRequest)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status404NotFound)]
    public async Task<ActionResult> GetOccurrencePreviewAsync(
        [NotEmptyIdentifier] Guid trainingSessionId,
        [FromQuery] OccurrencePreviewHttpRequest request,
        CancellationToken cancellationToken = default)
    {
        var preview = await trainingSessionApplicationService.GetOccurrencePreviewAsync(
            trainingSessionId, request.ToApplicationRequest(), cancellationToken);
        if (preview is null)
        {
            return NotFound();
        }

        return preview.Errors is null
            ? Ok(preview.ToHttp())
            : this.Problem(StatusCodes.Status400BadRequest, preview.Errors);
    }

    /// <summary>Adds all confirmed occurrences and commitments together. Read the session again after success.</summary>
    [Authorize(Policy = ActiveTrainerPolicy.Name)]
    [HttpPost("{trainingSessionId:guid}/occurrences/batch")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status400BadRequest)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status404NotFound)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status409Conflict)]
    public async Task<ActionResult> AddTrainingOccurrencesAsync(
        [NotEmptyIdentifier] Guid trainingSessionId,
        [FromBody] AddTrainingOccurrencesHttpRequest request,
        CancellationToken cancellationToken = default)
    {
        var result = await trainingSessionApplicationService.AddOccurrencesAsync(
            trainingSessionId, request.ToApplicationRequest(), cancellationToken);
        return result.Match<ActionResult>(NoContent, PlanningFailure);
    }

    private ActionResult PlanningFailure(IReadOnlyErrorCollection errors)
    {
        if (errors.Any(error => error.ErrorCode == ErrorCodes.NotFound))
        {
            return NotFound();
        }

        return errors.Any(error => IsCalendarConflict(error)
                                   || error.ErrorCode == ErrorCodes.ConcurrencyConflict)
            ? this.Problem(StatusCodes.Status409Conflict, errors)
            : this.Problem(StatusCodes.Status400BadRequest, errors);
    }

    /// <summary>
    /// Says how one of the caller's sessions is delivered, or changes it.
    /// </summary>
    /// <param name="trainingSessionId">The session the route names.</param>
    /// <param name="request">The mode, and the parts of the place and the remote room it needs.</param>
    /// <param name="ifMatch">The <c>ETag</c> the caller read, which this edit requires.</param>
    /// <param name="cancellationToken">Cancellation token for the asynchronous operation.</param>
    /// <returns>
    /// 200 OK with the session as it now stands, and its new version as an <c>ETag</c>.
    /// 400 Bad Request when the session refuses the delivery.
    /// 403 Forbidden when the caller is suspended.
    /// 404 Not Found when the caller has no such session.
    /// 412 Precondition Failed when the session changed since the caller read it.
    /// 428 Precondition Required when <c>If-Match</c> is missing.
    /// </returns>
    /// <remarks>
    /// An edit of what the caller read, so it carries <c>If-Match</c> like every edit of content
    /// (ADR 0010): two trainers' tabs describing the same session cannot overwrite each other.
    /// </remarks>
    [Authorize(Policy = ActiveTrainerPolicy.Name)]
    [HttpPut("{trainingSessionId:guid}/delivery")]
    [ProducesEntityTag]
    [ProducesResponseType(typeof(TrainingSessionHttpResponse), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status400BadRequest)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status404NotFound)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status409Conflict)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status412PreconditionFailed)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status428PreconditionRequired)]
    public async Task<ActionResult> ChangeTrainingSessionDeliveryAsync(
        [NotEmptyIdentifier] Guid trainingSessionId,
        [FromBody] ChangeTrainingSessionDeliveryHttpRequest request,
        [FromHeader(Name = "If-Match")] string? ifMatch,
        CancellationToken cancellationToken = default)
    {
        if (!EntityTag.TryParse(ifMatch, out var expectedVersion))
        {
            return this.PreconditionRequired();
        }

        var result = await trainingSessionApplicationService.ChangeDeliveryAsync(
            trainingSessionId, request.ToApplicationRequest(), expectedVersion, cancellationToken);

        return await DescribedAsync(result, trainingSessionId, cancellationToken);
    }

    /// <summary>
    /// Says when one of the caller's sessions can be enrolled in, or changes it.
    /// </summary>
    /// <param name="trainingSessionId">The session the route names.</param>
    /// <param name="request">When enrollment opens and closes, in Brussels local time.</param>
    /// <param name="ifMatch">The <c>ETag</c> the caller read, which this edit requires.</param>
    /// <param name="cancellationToken">Cancellation token for the asynchronous operation.</param>
    /// <returns>
    /// The outcomes <c>ChangeTrainingSessionDelivery</c> answers, for the enrollment period.
    /// </returns>
    [Authorize(Policy = ActiveTrainerPolicy.Name)]
    [HttpPut("{trainingSessionId:guid}/enrollment-period")]
    [ProducesEntityTag]
    [ProducesResponseType(typeof(TrainingSessionHttpResponse), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status400BadRequest)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status404NotFound)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status412PreconditionFailed)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status428PreconditionRequired)]
    public async Task<ActionResult> ChangeTrainingSessionEnrollmentPeriodAsync(
        [NotEmptyIdentifier] Guid trainingSessionId,
        [FromBody] ChangeTrainingSessionEnrollmentPeriodHttpRequest request,
        [FromHeader(Name = "If-Match")] string? ifMatch,
        CancellationToken cancellationToken = default)
    {
        if (!EntityTag.TryParse(ifMatch, out var expectedVersion))
        {
            return this.PreconditionRequired();
        }

        var result = await trainingSessionApplicationService.ChangeEnrollmentPeriodAsync(
            trainingSessionId, request.ToApplicationRequest(), expectedVersion, cancellationToken);

        return await DescribedAsync(result, trainingSessionId, cancellationToken);
    }

    /// <summary>
    /// Sets the number of participants below which one of the caller's sessions is not worth
    /// delivering.
    /// </summary>
    /// <param name="trainingSessionId">The session the route names.</param>
    /// <param name="request">The threshold.</param>
    /// <param name="ifMatch">The <c>ETag</c> the caller read, which this edit requires.</param>
    /// <param name="cancellationToken">Cancellation token for the asynchronous operation.</param>
    /// <returns>
    /// The outcomes <c>ChangeTrainingSessionDelivery</c> answers, for the minimum.
    /// </returns>
    [Authorize(Policy = ActiveTrainerPolicy.Name)]
    [HttpPut("{trainingSessionId:guid}/minimum-participants")]
    [ProducesEntityTag]
    [ProducesResponseType(typeof(TrainingSessionHttpResponse), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status400BadRequest)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status404NotFound)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status412PreconditionFailed)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status428PreconditionRequired)]
    public async Task<ActionResult> ChangeTrainingSessionMinimumParticipantsAsync(
        [NotEmptyIdentifier] Guid trainingSessionId,
        [FromBody] ChangeTrainingSessionMinimumParticipantsHttpRequest request,
        [FromHeader(Name = "If-Match")] string? ifMatch,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);

        if (!EntityTag.TryParse(ifMatch, out var expectedVersion))
        {
            return this.PreconditionRequired();
        }

        // Required by the contract, so model validation has already refused a missing one.
        var result = await trainingSessionApplicationService.ChangeMinimumParticipantsAsync(
            trainingSessionId, request.MinimumParticipants.GetValueOrDefault(), expectedVersion, cancellationToken);

        return await DescribedAsync(result, trainingSessionId, cancellationToken);
    }

    /// <summary>
    /// Sets what a seat in one of the caller's sessions costs: an amount excluding VAT, in euros,
    /// and a Belgian VAT rate (ADR 0124).
    /// </summary>
    /// <param name="trainingSessionId">The session the route names.</param>
    /// <param name="request">The amount excluding VAT and the rate.</param>
    /// <param name="ifMatch">The <c>ETag</c> the caller read, which this edit requires.</param>
    /// <param name="cancellationToken">Cancellation token for the asynchronous operation.</param>
    /// <returns>
    /// The outcomes <c>ChangeTrainingSessionDelivery</c> answers, for the price: 400 carries
    /// <c>TrainingSession.InvalidPrice</c>, <c>TrainingSession.UnknownVatRate</c> or
    /// <c>TrainingSession.PriceFrozen</c> once somebody has enrolled.
    /// </returns>
    [Authorize(Policy = ActiveTrainerPolicy.Name)]
    [HttpPut("{trainingSessionId:guid}/price")]
    [ProducesEntityTag]
    [ProducesResponseType(typeof(TrainingSessionHttpResponse), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status400BadRequest)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status404NotFound)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status412PreconditionFailed)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status428PreconditionRequired)]
    public async Task<ActionResult> ChangeTrainingSessionPriceAsync(
        [NotEmptyIdentifier] Guid trainingSessionId,
        [FromBody] ChangeTrainingSessionPriceHttpRequest request,
        [FromHeader(Name = "If-Match")] string? ifMatch,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);

        if (!EntityTag.TryParse(ifMatch, out var expectedVersion))
        {
            return this.PreconditionRequired();
        }

        var result = await trainingSessionApplicationService.ChangePriceAsync(
            trainingSessionId, request.ToApplicationRequest(), expectedVersion, cancellationToken);

        return await DescribedAsync(result, trainingSessionId, cancellationToken);
    }

    /// <summary>
    /// Offers one of the caller's draft sessions for enrollment.
    /// </summary>
    /// <remarks>
    /// No <c>If-Match</c>, as for a training: this is an action on the session, not an edit of what
    /// it says, and the race it could lose the session refuses by name — publishing a session that
    /// is published answers 409 rather than quietly succeeding.
    /// </remarks>
    /// <param name="trainingSessionId">The session the route names.</param>
    /// <param name="cancellationToken">Cancellation token for the asynchronous operation.</param>
    /// <returns>
    /// 204 No Content when the session is now offered for enrollment.
    /// 400 Bad Request carrying every rule the session does not satisfy yet, its training's offer
    /// included.
    /// 403 Forbidden when the caller is suspended.
    /// 404 Not Found when the caller has no such session.
    /// 409 Conflict when the session was already published, or another request changed it first.
    /// </returns>
    [Authorize(Policy = ActiveTrainerPolicy.Name)]
    [HttpPost("{trainingSessionId:guid}/publish")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status400BadRequest)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status404NotFound)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status409Conflict)]
    public async Task<ActionResult> PublishTrainingSessionAsync(
        [NotEmptyIdentifier] Guid trainingSessionId,
        CancellationToken cancellationToken = default)
        => Acted(
            await trainingSessionApplicationService.PublishAsync(trainingSessionId, cancellationToken),
            TrainingSessionErrorCodes.NotDraft);

    /// <summary>
    /// Returns the caller's published session to draft before its first enrollment and first occurrence.
    /// </summary>
    /// <remarks>
    /// The session keeps everything it says and the hours it holds in its trainer's calendar. No
    /// <c>If-Match</c>, for the reason publishing asks for none.
    /// </remarks>
    /// <param name="trainingSessionId">The session the route names.</param>
    /// <param name="cancellationToken">Cancellation token for the asynchronous operation.</param>
    /// <returns>
    /// 204 No Content when the session is a draft again.
    /// 400 Bad Request when anyone ever enrolled, the session has started, or it is kept for its
    /// participants.
    /// 403 Forbidden when the caller is suspended.
    /// 404 Not Found when the caller has no such session.
    /// 409 Conflict when the session was not published, or another request changed it first.
    /// </returns>
    [Authorize(Policy = ActiveTrainerPolicy.Name)]
    [HttpPost("{trainingSessionId:guid}/unpublish")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status400BadRequest)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status404NotFound)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status409Conflict)]
    public async Task<ActionResult> UnpublishTrainingSessionAsync(
        [NotEmptyIdentifier] Guid trainingSessionId,
        CancellationToken cancellationToken = default)
        => Acted(
            await trainingSessionApplicationService.UnpublishAsync(trainingSessionId, cancellationToken),
            TrainingSessionErrorCodes.NotPublished);

    /// <summary>Invite a member after closing. Only the recipient can accept.</summary>
    [Authorize(Policy = ActiveTrainerPolicy.Name)]
    [HttpPost("{trainingSessionId:guid}/late-invitations")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status400BadRequest)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status404NotFound)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status409Conflict)]
    public async Task<ActionResult> InviteAfterCloseAsync(
        [NotEmptyIdentifier] Guid trainingSessionId,
        [FromBody] LateInvitationHttpRequest request,
        CancellationToken cancellationToken = default)
        => Acted(
            await trainingSessionApplicationService.InviteAfterCloseAsync(
                trainingSessionId, request.ToApplicationRequest(), cancellationToken),
            TrainingSessionErrorCodes.NotPublished);

    /// <summary>
    /// Discards one of the caller's drafts, and gives its hours back to the trainer's calendar.
    /// </summary>
    /// <remarks>
    /// Only drafts without enrollment history can be deleted. No <c>If-Match</c>, as
    /// for deleting a training: discarding a draft twice finds nothing the second time.
    /// </remarks>
    /// <param name="trainingSessionId">The session the route names.</param>
    /// <param name="cancellationToken">Cancellation token for the asynchronous operation.</param>
    /// <returns>
    /// 204 No Content when the draft is gone.
    /// 400 Bad Request when the draft has enrollment history.
    /// 403 Forbidden when the caller is suspended.
    /// 404 Not Found when the caller has no such session.
    /// 409 Conflict when the session is not a draft — a published one is canceled instead — or
    /// another request changed it first.
    /// </returns>
    [Authorize(Policy = ActiveTrainerPolicy.Name)]
    [HttpDelete("{trainingSessionId:guid}")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status400BadRequest)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status404NotFound)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status409Conflict)]
    public async Task<ActionResult> DiscardTrainingSessionAsync(
        [NotEmptyIdentifier] Guid trainingSessionId,
        CancellationToken cancellationToken = default)
        => Acted(
            await trainingSessionApplicationService.DiscardAsync(trainingSessionId, cancellationToken),
            TrainingSessionErrorCodes.NotDraft);

    /// <summary>Refuses a confirmed enrollment before the first occurrence (ADR 0147).</summary>
    /// <param name="trainingSessionId">The trainer's session.</param>
    /// <param name="enrollmentId">The enrollment in that session.</param>
    /// <param name="request">The confidential motive.</param>
    /// <param name="cancellationToken">A token to cancel the operation.</param>
    /// <returns>204 on success, 400 on invalid input or a late refusal, 404 outside this session, 409 on conflict.</returns>
    [Authorize(Policy = ActiveTrainerPolicy.Name)]
    [Authorize(Policy = MemberPolicy.Name)]
    [HttpPost("{trainingSessionId:guid}/enrollments/{enrollmentId:guid}/refuse")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status400BadRequest)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status404NotFound)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status409Conflict)]
    public async Task<ActionResult> RefuseEnrollmentAsync(
        [NotEmptyIdentifier] Guid trainingSessionId,
        [NotEmptyIdentifier] Guid enrollmentId,
        [FromBody] RefuseEnrollmentHttpRequest request,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);

        return Acted(
            await trainingSessionApplicationService.RefuseEnrollmentAsync(
                trainingSessionId, enrollmentId, request.Motive, request.Explanation, cancellationToken),
            EnrollmentErrorCodes.NotActive);
    }

    /// <summary>Approves or refuses a participant's request for a break (ADR 0199).</summary>
    /// <param name="trainingSessionId">The session the caller is responsible for.</param>
    /// <param name="enrollmentId">The enrollment in that session.</param>
    /// <param name="request">The answer, and the request it answers.</param>
    /// <param name="cancellationToken">A token to cancel the operation.</param>
    /// <returns>
    /// 204 on success, 400 to approve it once one of its classes has started, 404 outside the caller's
    /// session, 409 when the request changed, was answered or a class changed since it was made.
    /// </returns>
    [Authorize(Policy = ActiveTrainerPolicy.Name)]
    [Authorize(Policy = MemberPolicy.Name)]
    [HttpPost("{trainingSessionId:guid}/enrollments/{enrollmentId:guid}/participation-break/decision")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status400BadRequest)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status404NotFound)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status409Conflict)]
    public async Task<ActionResult> DecideParticipationBreakAsync(
        [NotEmptyIdentifier] Guid trainingSessionId,
        [NotEmptyIdentifier] Guid enrollmentId,
        [FromBody] DecideParticipationBreakHttpRequest request,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);

        return Acted(
            await trainingSessionApplicationService.DecideBreakAsync(
                trainingSessionId, enrollmentId, request.RequestedAt, request.Approved, cancellationToken),
            EnrollmentErrorCodes.NotActive,
            EnrollmentErrorCodes.BreakChanged);
    }

    /// <summary>Record a reprimand without ending the enrollment.</summary>
    [Authorize(Policy = ActiveTrainerPolicy.Name)]
    [Authorize(Policy = MemberPolicy.Name)]
    [HttpPost("{trainingSessionId:guid}/enrollments/{enrollmentId:guid}/reprimands")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status400BadRequest)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status404NotFound)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status409Conflict)]
    public async Task<ActionResult> RecordReprimandAsync(
        [NotEmptyIdentifier] Guid trainingSessionId,
        [NotEmptyIdentifier] Guid enrollmentId,
        [FromBody] RecordReprimandHttpRequest request,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);

        return Acted(
            await trainingSessionApplicationService.RecordReprimandAsync(
                trainingSessionId, enrollmentId, request.Severity, request.Justification, cancellationToken),
            EnrollmentErrorCodes.NotActive);
    }

    /// <summary>Record a meeting, signature or refusal.</summary>
    [Authorize(Policy = ActiveTrainerPolicy.Name)]
    [Authorize(Policy = MemberPolicy.Name)]
    [HttpPost("{trainingSessionId:guid}/enrollments/{enrollmentId:guid}/document")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status400BadRequest)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status404NotFound)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status409Conflict)]
    public async Task<ActionResult> RecordExclusionDocumentAsync(
        [NotEmptyIdentifier] Guid trainingSessionId,
        [NotEmptyIdentifier] Guid enrollmentId,
        [FromBody] ExclusionDocumentHttpRequest request,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);

        return Acted(
            await trainingSessionApplicationService.RecordExclusionDocumentAsync(
                trainingSessionId, enrollmentId, request.Action, cancellationToken),
            EnrollmentErrorCodes.NotExcluded);
    }

    /// <summary>Exclude a participant from a session in progress.</summary>
    [Authorize(Policy = ActiveTrainerPolicy.Name)]
    [Authorize(Policy = MemberPolicy.Name)]
    [HttpPost("{trainingSessionId:guid}/enrollments/{enrollmentId:guid}/exclude")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status400BadRequest)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status404NotFound)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status409Conflict)]
    public async Task<ActionResult> ExcludeEnrollmentAsync(
        [NotEmptyIdentifier] Guid trainingSessionId,
        [NotEmptyIdentifier] Guid enrollmentId,
        [FromBody] ExcludeEnrollmentHttpRequest request,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);

        return Acted(
            await trainingSessionApplicationService.ExcludeEnrollmentAsync(
                trainingSessionId, enrollmentId, request.Motive, request.Explanation, cancellationToken),
            EnrollmentErrorCodes.NotActive);
    }

    /// <summary>
    /// Cancels one of the caller's published sessions, for a cause they choose, and gives its hours
    /// back to the trainer's calendar.
    /// </summary>
    /// <remarks>
    /// A session somebody joined may be canceled too: what becomes of their enrollment belongs to
    /// a context this platform does not model yet. The cause is what participants will be told;
    /// the note stays the trainer's. No <c>If-Match</c>, for the reason publishing asks for none.
    /// </remarks>
    /// <param name="trainingSessionId">The session the route names.</param>
    /// <param name="request">The cause, and an optional confidential note.</param>
    /// <param name="cancellationToken">Cancellation token for the asynchronous operation.</param>
    /// <returns>
    /// 204 No Content when the session is canceled.
    /// 400 Bad Request when the cause is not one a trainer chooses, the note is blank or too long,
    /// the session is a draft — a draft is discarded instead — or every occurrence is over.
    /// 403 Forbidden when the caller is suspended.
    /// 404 Not Found when the caller has no such session.
    /// 409 Conflict when the session was already canceled, or another request changed it first.
    /// </returns>
    [Authorize(Policy = ActiveTrainerPolicy.Name)]
    [HttpPost("{trainingSessionId:guid}/cancel")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status400BadRequest)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status404NotFound)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status409Conflict)]
    public async Task<ActionResult> CancelTrainingSessionAsync(
        [NotEmptyIdentifier] Guid trainingSessionId,
        [FromBody] CancelTrainingSessionHttpRequest request,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);

        return Acted(
            await trainingSessionApplicationService.CancelAsync(
                trainingSessionId, request.ToApplicationRequest(), cancellationToken),
            TrainingSessionErrorCodes.Canceled);
    }

    /// <summary>
    /// Moves an occurrence of one of the caller's sessions by an ordinary edit, which leaves no
    /// trace, in the session and its trainer's calendar at once.
    /// </summary>
    /// <remarks>
    /// An edit of what the session says, so it is made on the version the caller read, sent in
    /// <c>If-Match</c>. Allowed until somebody enrolls or, once the session is published, until the
    /// occurrence begins; after that a move is a reschedule.
    /// </remarks>
    /// <param name="trainingSessionId">The session the route names.</param>
    /// <param name="trainingOccurrenceId">The occurrence the route names.</param>
    /// <param name="request">The new day and hours, in Brussels.</param>
    /// <param name="ifMatch">The version the caller read.</param>
    /// <param name="cancellationToken">Cancellation token for the asynchronous operation.</param>
    /// <returns>
    /// 200 OK with the session and its new version as an <c>ETag</c>.
    /// 400 Bad Request when the hours do not exist in Brussels, start in the past, overlap another
    /// occurrence of the session, somebody has enrolled, or a published occurrence has begun.
    /// 403 Forbidden when the caller is suspended.
    /// 404 Not Found when the caller has no such session, or it no such occurrence.
    /// 409 Conflict when the trainer is committed elsewhere at those hours.
    /// 412 Precondition Failed when the session changed since the caller read it.
    /// 428 Precondition Required without <c>If-Match</c>.
    /// </returns>
    [Authorize(Policy = ActiveTrainerPolicy.Name)]
    [HttpPut("{trainingSessionId:guid}/occurrences/{trainingOccurrenceId:guid}")]
    [ProducesEntityTag]
    [ProducesResponseType(typeof(TrainingSessionHttpResponse), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status400BadRequest)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status404NotFound)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status409Conflict)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status412PreconditionFailed)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status428PreconditionRequired)]
    public async Task<ActionResult> ChangeTrainingOccurrenceScheduleAsync(
        [NotEmptyIdentifier] Guid trainingSessionId,
        [NotEmptyIdentifier] Guid trainingOccurrenceId,
        [FromBody] ChangeTrainingOccurrenceScheduleHttpRequest request,
        [FromHeader(Name = "If-Match")] string? ifMatch,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);

        if (!EntityTag.TryParse(ifMatch, out var expectedVersion))
        {
            return this.PreconditionRequired();
        }

        var result = await trainingSessionApplicationService.ChangeOccurrenceScheduleAsync(
            trainingSessionId, trainingOccurrenceId, request.ToApplicationRequest(), expectedVersion, cancellationToken);

        return await DescribedAsync(result, trainingSessionId, cancellationToken);
    }

    /// <summary>
    /// Takes an occurrence out of one of the caller's sessions, and gives its hours back.
    /// </summary>
    /// <remarks>
    /// An edit of what the session says, made on the version sent in <c>If-Match</c>. Allowed until
    /// somebody enrolls, and never for the last occurrence of a published session or for one of its
    /// occurrences that has begun.
    /// </remarks>
    /// <param name="trainingSessionId">The session the route names.</param>
    /// <param name="trainingOccurrenceId">The occurrence the route names.</param>
    /// <param name="ifMatch">The version the caller read.</param>
    /// <param name="cancellationToken">Cancellation token for the asynchronous operation.</param>
    /// <returns>
    /// 200 OK with the session and its new version as an <c>ETag</c>.
    /// 400 Bad Request when somebody has enrolled, or the occurrence of a published session is its
    /// last or has begun.
    /// 403 Forbidden when the caller is suspended.
    /// 404 Not Found when the caller has no such session, or it no such occurrence.
    /// 412 Precondition Failed when the session changed since the caller read it.
    /// 428 Precondition Required without <c>If-Match</c>.
    /// </returns>
    [Authorize(Policy = ActiveTrainerPolicy.Name)]
    [HttpDelete("{trainingSessionId:guid}/occurrences/{trainingOccurrenceId:guid}")]
    [ProducesEntityTag]
    [ProducesResponseType(typeof(TrainingSessionHttpResponse), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status400BadRequest)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status404NotFound)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status412PreconditionFailed)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status428PreconditionRequired)]
    public async Task<ActionResult> RemoveTrainingOccurrenceAsync(
        [NotEmptyIdentifier] Guid trainingSessionId,
        [NotEmptyIdentifier] Guid trainingOccurrenceId,
        [FromHeader(Name = "If-Match")] string? ifMatch,
        CancellationToken cancellationToken = default)
    {
        if (!EntityTag.TryParse(ifMatch, out var expectedVersion))
        {
            return this.PreconditionRequired();
        }

        var result = await trainingSessionApplicationService.RemoveOccurrenceAsync(
            trainingSessionId, trainingOccurrenceId, expectedVersion, cancellationToken);

        return await DescribedAsync(result, trainingSessionId, cancellationToken);
    }

    /// <summary>
    /// Reschedules an occurrence of one of the caller's published sessions, and keeps the trace.
    /// </summary>
    /// <remarks>
    /// The occurrence keeps its duration and moves in the session and its trainer's calendar at
    /// once; its history records the previous and the new hours, the reason, the instant, the
    /// caller's account and the note. A <c>Planned</c> move is recorded at least 48 hours before the
    /// occurrence starts; an <c>Unforeseen</c> one owes no notice, until the occurrence is over. An
    /// action that leaves a record, so no <c>If-Match</c>.
    /// </remarks>
    /// <param name="trainingSessionId">The session the route names.</param>
    /// <param name="trainingOccurrenceId">The occurrence the route names.</param>
    /// <param name="request">The new day and hours, the reason, and an optional note.</param>
    /// <param name="cancellationToken">Cancellation token for the asynchronous operation.</param>
    /// <returns>
    /// 204 No Content when the occurrence moved.
    /// 400 Bad Request on an unknown reason, a note blank or too long, hours that do not exist in
    /// Brussels, a changed duration, too short a notice, an occurrence that is over, or a session
    /// that is not published.
    /// 403 Forbidden when the caller is suspended.
    /// 404 Not Found when the caller has no such session, or it no such occurrence.
    /// 409 Conflict when the trainer is committed elsewhere at those hours, or another request
    /// changed the session first.
    /// </returns>
    [Authorize(Policy = ActiveTrainerPolicy.Name)]
    [HttpPost("{trainingSessionId:guid}/occurrences/{trainingOccurrenceId:guid}/reschedule")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status400BadRequest)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status404NotFound)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status409Conflict)]
    public async Task<ActionResult> RescheduleTrainingOccurrenceAsync(
        [NotEmptyIdentifier] Guid trainingSessionId,
        [NotEmptyIdentifier] Guid trainingOccurrenceId,
        [FromBody] RescheduleTrainingOccurrenceHttpRequest request,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);

        return Acted(
            await trainingSessionApplicationService.RescheduleOccurrenceAsync(
                trainingSessionId, trainingOccurrenceId, request.ToApplicationRequest(), cancellationToken));
    }

    /// <summary>Reads back the edited session and its version or reports the reason for refusal.</summary>
    private async Task<ActionResult> DescribedAsync(
        Result result,
        Guid trainingSessionId,
        CancellationToken cancellationToken)
        => await result.MatchAsync<ActionResult>(
            onSuccess: async () => (await trainingSessionApplicationService.GetByIdAsync(trainingSessionId, cancellationToken))
                .Match<ActionResult>(
                    trainingSession =>
                    {
                        // The ETag answered here is what the caller sends back to edit again.
                        this.SetETag(trainingSession.RowVersion);
                        return Ok(trainingSession.ToHttp());
                    },
                    _ => NotFound()),
            onFailure: errors => ValueTask.FromResult<ActionResult>(errors.Any(IsNotFound) ? NotFound()
                : errors.Any(error => error.ErrorCode == ErrorCodes.ConcurrencyConflict)
                    ? this.Problem(StatusCodes.Status412PreconditionFailed, errors)
                    : errors.Any(IsCalendarConflict)
                        ? this.Problem(StatusCodes.Status409Conflict, errors)
                        : this.Problem(StatusCodes.Status400BadRequest, errors)));

    /// <summary>
    /// Answers an action on a session: no content, or the status the refusal deserves. A session
    /// already where the action would take it, or changed by another request first, is a conflict.
    /// </summary>
    private ActionResult Acted(Result result, params ErrorCode[] conflicts)
        => result.Match<ActionResult>(
            NoContent,
            errors => errors.Any(IsNotFound) ? NotFound()
                : errors.Any(error => IsCalendarConflict(error)
                                      || conflicts.Contains(error.ErrorCode)
                                      || error.ErrorCode == ErrorCodes.ConcurrencyConflict)
                    ? this.Problem(StatusCodes.Status409Conflict, errors)
                    : this.Problem(StatusCodes.Status400BadRequest, errors));

    private static bool IsCalendarConflict(Error error)
        => error.ErrorCode == TrainerCalendarErrorCodes.Overlap
           || error.ErrorCode == TrainerCalendarErrorCodes.InsufficientTravelTime
           || error.ErrorCode == TrainerCalendarErrorCodes.Unavailable;

    // A session the caller does not have, or an occurrence the session does not have: either way
    // the address names nothing of theirs.
    private static bool IsNotFound(Error error)
        => error.ErrorCode == ErrorCodes.NotFound || error.ErrorCode == TrainingSessionErrorCodes.UnknownOccurrence;
}
