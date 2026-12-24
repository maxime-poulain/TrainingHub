using TrainingHub.Shared;
using TrainingHub.Shared.Application.Accounts;
using TrainingHub.Shared.Application.Queries;
using TrainingHub.Shared.Common.Errors;
using TrainingHub.Shared.Common.Pagination;
using TrainingHub.Shared.Common.Results;
using TrainingHub.Shared.Scheduling.Application.Changes;
using TrainingHub.Shared.Scheduling.Application.Dtos.Enrollments;
using TrainingHub.Shared.Scheduling.Application.Dtos.TrainingSessions;
using TrainingHub.Shared.Scheduling.Application.Factories;
using TrainingHub.Shared.Scheduling.Application.Projections;
using TrainingHub.Shared.Scheduling.Application.Queries;
using TrainingHub.Shared.Scheduling.Domain;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.AttendanceSheetAggregate;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.EnrollmentAggregate;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.TrainerCalendarAggregate;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.TrainingSessionAggregate;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.TrainingSessionAggregate.ValueObjects;

namespace TrainingHub.DDD.Scheduling.Application.Services.TrainingSessionServices;

/// <summary>
/// The use cases of a training session in the layered stack.
/// </summary>
public interface ITrainingSessionApplicationService
{
    /// <summary>Authorize a single private invitation without reopening enrollment.</summary>
    Task<Result> InviteAfterCloseAsync(Guid trainingSessionId, LateInvitationRequest request,
        CancellationToken cancellationToken = default);

    /// <summary>Previews local dates against the caller's calendar without committing any hours.</summary>
    Task<OccurrencePreviewDto?> GetOccurrencePreviewAsync(
        Guid trainingSessionId,
        OccurrencePreviewRequest request,
        CancellationToken cancellationToken = default);

    /// <summary>Appends every selected occurrence and commitment in one save.</summary>
    Task<Result> AddOccurrencesAsync(
        Guid trainingSessionId,
        OccurrenceSelectionRequest request,
        CancellationToken cancellationToken = default);

    /// <summary>
    /// Creates a draft session for a training the caller owns.
    /// </summary>
    /// <param name="request">The training the session will deliver.</param>
    /// <param name="cancellationToken">A token to cancel the use case.</param>
    /// <returns>
    /// The identifier of the draft, or <see cref="ErrorCodes.NotFound"/> when the caller owns no such
    /// training.
    /// </returns>
    Task<Result<Guid>> CreateAsync(
        TrainingSessionCreationRequest request,
        CancellationToken cancellationToken = default);

    /// <summary>
    /// Reads one session, and only if the caller is its trainer.
    /// </summary>
    /// <param name="trainingSessionId">The session to read.</param>
    /// <param name="cancellationToken">A token to cancel the read.</param>
    /// <returns>The session, or <see cref="ErrorCodes.NotFound"/> when the caller has no such session.</returns>
    Task<Result<TrainingSessionDto>> GetByIdAsync(
        Guid trainingSessionId,
        CancellationToken cancellationToken = default);

    /// <summary>
    /// Reads one page of the caller's sessions of one of their trainings, whatever their status.
    /// </summary>
    /// <param name="trainingId">The training.</param>
    /// <param name="paging">The page asked for.</param>
    /// <param name="cancellationToken">A token to cancel the read.</param>
    /// <returns>The page, newest first; empty for a training that is somebody else's.</returns>
    Task<PagedResult<TrainingSessionDto>> GetByTrainingAsync(
        Guid trainingId,
        PageRequest paging,
        CancellationToken cancellationToken = default);

    /// <summary>
    /// Reads the participants of one of the caller's sessions: who holds a seat, and which kind.
    /// </summary>
    /// <param name="trainingSessionId">The session.</param>
    /// <param name="paging">The page asked for.</param>
    /// <param name="cancellationToken">A token to cancel the read.</param>
    /// <returns>One page of the participants, newest first; somebody else's session is not found.</returns>
    Task<Result<PagedResult<SessionParticipantDto>>> GetParticipantsAsync(
        Guid trainingSessionId,
        PageRequest paging,
        CancellationToken cancellationToken = default);

    /// <summary>Exclude a participant from a session in progress.</summary>
    Task<Result> ExcludeEnrollmentAsync(
        Guid trainingSessionId,
        Guid enrollmentId,
        string motive,
        string? explanation,
        CancellationToken cancellationToken = default);

    /// <summary>Record a reprimand without ending the enrollment.</summary>
    Task<Result> RecordReprimandAsync(
        Guid trainingSessionId,
        Guid enrollmentId,
        string severity,
        string justification,
        CancellationToken cancellationToken = default);

    /// <summary>Record a meeting, signature or refusal.</summary>
    Task<Result> RecordExclusionDocumentAsync(
        Guid trainingSessionId,
        Guid enrollmentId,
        string action,
        CancellationToken cancellationToken = default);

    /// <summary>Correct a reprimand as an administrator.</summary>
    Task<Result> CorrectReprimandAsync(
        Guid trainingSessionId,
        Guid enrollmentId,
        int index,
        string justification,
        CancellationToken cancellationToken = default);

    /// <summary>Correct an exclusion as an administrator.</summary>
    Task<Result> ReinstateEnrollmentAsync(
        Guid trainingSessionId,
        Guid enrollmentId,
        string justification,
        CancellationToken cancellationToken = default);

    /// <summary>Approves or refuses a participant's request for a break, as the trainer responsible for the session (ADR 0199).</summary>
    /// <param name="trainingSessionId">The caller's session.</param>
    /// <param name="enrollmentId">The enrollment in that session.</param>
    /// <param name="requestedAt">When the request the caller read was made.</param>
    /// <param name="approved">Whether they approve it.</param>
    /// <param name="cancellationToken">A token to cancel the use case.</param>
    /// <returns>Success, or why the answer was refused; somebody else's session is not found.</returns>
    Task<Result> DecideBreakAsync(
        Guid trainingSessionId,
        Guid enrollmentId,
        DateTimeOffset requestedAt,
        bool approved,
        CancellationToken cancellationToken = default);

    /// <summary>Refuses a confirmed enrollment before the first occurrence of the caller's session.</summary>
    Task<Result> RefuseEnrollmentAsync(
        Guid trainingSessionId,
        Guid enrollmentId,
        string motive,
        string? explanation,
        CancellationToken cancellationToken = default);

    /// <summary>
    /// Plans an occurrence of a session and commits its trainer to it, in one transaction.
    /// </summary>
    /// <param name="trainingSessionId">The session the occurrence is added to.</param>
    /// <param name="request">When the occurrence takes place, in Brussels local time.</param>
    /// <param name="cancellationToken">A token to cancel the use case.</param>
    /// <returns>
    /// The identifier of the planned occurrence, or the rule of the session or of the calendar that
    /// refused it.
    /// </returns>
    Task<Result<Guid>> PlanOccurrenceAsync(
        Guid trainingSessionId,
        TrainingOccurrencePlanningRequest request,
        CancellationToken cancellationToken = default);

    /// <summary>
    /// Says how a session is delivered, or changes it, on the version the caller read.
    /// </summary>
    /// <param name="trainingSessionId">The session to describe.</param>
    /// <param name="request">The mode, and the parts of the place and the remote room it needs.</param>
    /// <param name="expectedVersion">The version the caller read, from <c>If-Match</c>.</param>
    /// <param name="cancellationToken">A token to cancel the use case.</param>
    /// <returns>
    /// Success, <see cref="ErrorCodes.NotFound"/> when the caller has no such session,
    /// <see cref="ErrorCodes.ConcurrencyConflict"/> when it changed since it was read, or every rule
    /// that refused the delivery.
    /// </returns>
    Task<Result> ChangeDeliveryAsync(
        Guid trainingSessionId,
        TrainingSessionDeliveryRequest request,
        byte[] expectedVersion,
        CancellationToken cancellationToken = default);

    /// <summary>
    /// Says when a session can be enrolled in, or changes it, on the version the caller read.
    /// </summary>
    /// <param name="trainingSessionId">The session to describe.</param>
    /// <param name="request">When enrollment opens and closes, in Brussels local time.</param>
    /// <param name="expectedVersion">The version the caller read, from <c>If-Match</c>.</param>
    /// <param name="cancellationToken">A token to cancel the use case.</param>
    /// <returns>The outcomes <see cref="ChangeDeliveryAsync"/> describes.</returns>
    Task<Result> ChangeEnrollmentPeriodAsync(
        Guid trainingSessionId,
        TrainingSessionEnrollmentPeriodRequest request,
        byte[] expectedVersion,
        CancellationToken cancellationToken = default);

    /// <summary>
    /// Sets the number of participants below which a session is not worth delivering, on the
    /// version the caller read.
    /// </summary>
    /// <param name="trainingSessionId">The session to describe.</param>
    /// <param name="minimumParticipants">The threshold.</param>
    /// <param name="expectedVersion">The version the caller read, from <c>If-Match</c>.</param>
    /// <param name="cancellationToken">A token to cancel the use case.</param>
    /// <returns>The outcomes <see cref="ChangeDeliveryAsync"/> describes.</returns>
    Task<Result> ChangeMinimumParticipantsAsync(
        Guid trainingSessionId,
        int minimumParticipants,
        byte[] expectedVersion,
        CancellationToken cancellationToken = default);

    /// <summary>
    /// Sets what a seat in one of the caller's sessions costs, on the version the caller read.
    /// </summary>
    /// <param name="trainingSessionId">The session to describe.</param>
    /// <param name="request">The amount excluding VAT and the rate.</param>
    /// <param name="expectedVersion">The version the caller read, from <c>If-Match</c>.</param>
    /// <param name="cancellationToken">A token to cancel the use case.</param>
    /// <returns>
    /// Success, <see cref="ErrorCodes.NotFound"/> when the caller has no such session,
    /// <see cref="ErrorCodes.ConcurrencyConflict"/> when it is no longer at the version they read, or
    /// every refusal of the price, or the session's.
    /// </returns>
    Task<Result> ChangePriceAsync(
        Guid trainingSessionId,
        TrainingSessionPriceRequest request,
        byte[] expectedVersion,
        CancellationToken cancellationToken = default);

    /// <summary>
    /// Offers one of the caller's draft sessions for enrollment.
    /// </summary>
    /// <param name="trainingSessionId">The session to publish.</param>
    /// <param name="cancellationToken">A token to cancel the use case.</param>
    /// <returns>
    /// Success; <see cref="ErrorCodes.NotFound"/> when the caller has no such session;
    /// <see cref="ErrorCodes.ConcurrencyConflict"/> when another request changed it first; or every
    /// rule the session does not satisfy yet, its training's offer included.
    /// </returns>
    Task<Result> PublishAsync(Guid trainingSessionId, CancellationToken cancellationToken = default);

    /// <summary>
    /// Returns the caller's published session to draft before its first enrollment and first occurrence.
    /// </summary>
    /// <param name="trainingSessionId">The session to unpublish.</param>
    /// <param name="cancellationToken">A token to cancel the use case.</param>
    /// <returns>The outcomes <see cref="PublishAsync"/> describes, or the rule that refused it.</returns>
    Task<Result> UnpublishAsync(Guid trainingSessionId, CancellationToken cancellationToken = default);

    /// <summary>
    /// Discards one of the caller's drafts, and gives its hours back to the trainer's calendar.
    /// </summary>
    /// <param name="trainingSessionId">The draft to discard.</param>
    /// <param name="cancellationToken">A token to cancel the use case.</param>
    /// <returns>
    /// Success; <see cref="ErrorCodes.NotFound"/> when the caller has no such session;
    /// <see cref="ErrorCodes.ConcurrencyConflict"/> when another request changed it first; or the
    /// refusal of a session that is not a draft.
    /// </returns>
    Task<Result> DiscardAsync(Guid trainingSessionId, CancellationToken cancellationToken = default);

    /// <summary>
    /// Cancels one of the caller's published sessions for a cause they choose, and gives its hours
    /// back to the trainer's calendar.
    /// </summary>
    /// <param name="trainingSessionId">The session to cancel.</param>
    /// <param name="request">The cause, and an optional confidential note.</param>
    /// <param name="cancellationToken">A token to cancel the use case.</param>
    /// <returns>
    /// The outcomes <see cref="DiscardAsync"/> describes, every refusal of the cause and the note,
    /// or the rule of the session that refused it.
    /// </returns>
    Task<Result> CancelAsync(
        Guid trainingSessionId,
        TrainingSessionCancellationRequest request,
        CancellationToken cancellationToken = default);

    /// <summary>
    /// Moves an occurrence of one of the caller's sessions by an ordinary edit, which leaves no
    /// trace, in the session and the trainer's calendar at once, on the version the caller read.
    /// </summary>
    /// <remarks>
    /// Allowed until somebody enrolls or, once the session is published, until the occurrence
    /// begins; after that a move is a reschedule.
    /// </remarks>
    /// <param name="trainingSessionId">The session.</param>
    /// <param name="trainingOccurrenceId">The occurrence to move.</param>
    /// <param name="request">The new day and hours, in Brussels.</param>
    /// <param name="expectedVersion">The version the caller read, from <c>If-Match</c>.</param>
    /// <param name="cancellationToken">A token to cancel the use case.</param>
    /// <returns>
    /// Success; <see cref="ErrorCodes.NotFound"/> when the caller has no such session;
    /// <see cref="ErrorCodes.ConcurrencyConflict"/> when it is no longer at the version they read;
    /// or what the session or the calendar refused.
    /// </returns>
    Task<Result> ChangeOccurrenceScheduleAsync(
        Guid trainingSessionId,
        Guid trainingOccurrenceId,
        TrainingOccurrencePlanningRequest request,
        byte[] expectedVersion,
        CancellationToken cancellationToken = default);

    /// <summary>
    /// Takes an occurrence out of one of the caller's sessions and gives its hours back, on the
    /// version the caller read.
    /// </summary>
    /// <param name="trainingSessionId">The session.</param>
    /// <param name="trainingOccurrenceId">The occurrence to remove.</param>
    /// <param name="expectedVersion">The version the caller read, from <c>If-Match</c>.</param>
    /// <param name="cancellationToken">A token to cancel the use case.</param>
    /// <returns>The outcomes <see cref="ChangeOccurrenceScheduleAsync"/> describes.</returns>
    Task<Result> RemoveOccurrenceAsync(
        Guid trainingSessionId,
        Guid trainingOccurrenceId,
        byte[] expectedVersion,
        CancellationToken cancellationToken = default);

    /// <summary>
    /// Reschedules an occurrence of one of the caller's published sessions, and keeps the trace:
    /// the previous and the new schedule, the reason, the instant, the caller's account and the
    /// note.
    /// </summary>
    /// <param name="trainingSessionId">The session.</param>
    /// <param name="trainingOccurrenceId">The occurrence to move.</param>
    /// <param name="request">The new day and hours, the reason, and an optional note.</param>
    /// <param name="cancellationToken">A token to cancel the use case.</param>
    /// <returns>
    /// The outcomes <see cref="DiscardAsync"/> describes, every refusal of the request's parts, or
    /// the rule that refused the move.
    /// </returns>
    Task<Result> RescheduleOccurrenceAsync(
        Guid trainingSessionId,
        Guid trainingOccurrenceId,
        TrainingOccurrenceRescheduleRequest request,
        CancellationToken cancellationToken = default);
}

/// <summary>
/// Drives <see cref="TrainingSession"/> and the <see cref="TrainerCalendar"/> of its trainer.
/// </summary>
/// <remarks>
/// <para>
/// <b>The session's trainer is the trainer who owns the training.</b> That fact belongs to the
/// Training Catalog, which this context may not reference, so it is asked through
/// <see cref="ITrainingOwnerQuery"/> (ADR 0116, ADR 0120). A training that does not exist and a
/// training that is somebody else's answer the same thing, because to this caller they are the
/// same thing: not a training a session can be created for.
/// </para>
/// <para>
/// <b>Planning an occurrence changes two aggregates in one transaction.</b> The session decides
/// whether the occurrence fits among its own; the calendar decides whether the trainer is free,
/// which one session cannot see. <see cref="TrainingSessionPlanningDomainService"/> asks both and
/// changes them together, so the rule is written once for both stacks (ADR 0117); this service
/// loads them and saves them. Both are staged and committed by one save through
/// <see cref="ISchedulingUnitOfWork"/>, so neither is ever written without the other, and two
/// requests racing for the same slot meet on the calendar's version, where one of them loses.
/// </para>
/// <para>
/// <b>The clock is read once.</b> The same instant is handed to the session and to the calendar,
/// so the two are judged at the same moment (ADR 0113).
/// </para>
/// <para>
/// <b>Describing a session is an edit of what the caller read.</b> Its delivery, its enrollment
/// period and its minimum are changed on the version the caller sends in <c>If-Match</c>, and a
/// session that moved since is refused rather than overwritten (ADR 0010). That guard is
/// <see cref="OwnTrainingSessionChange"/>, which the CQRS stack's handlers go through too; this service
/// builds the change.
/// </para>
/// <para>
/// <b>A change answers whether it was made, and nothing else</b>, as a CQRS command does: what the
/// session became is read back through <see cref="ITrainingSessionApplicationService.GetByIdAsync"/>.
/// A creation is the one exception, as it is in the domain: it answers the identifier of what it
/// created, minted by the domain's identifier type (ADR 0129).
/// </para>
/// <para>
/// <b>Publishing and unpublishing are actions on the session</b>, not edits of what it says, so
/// they ask for no version, as for a training. Whether the training is on offer is the Catalog's
/// fact, which the session asks for itself through <see cref="ITrainingOffer"/> (ADR 0119).
/// </para>
/// </remarks>
/// <param name="trainingSessionRepository">Where sessions are loaded and staged.</param>
/// <param name="trainerCalendarRepository">Where the trainer's calendar is loaded and staged.</param>
/// <param name="trainingOwnerQuery">The Catalog's answer to which trainer owns a training.</param>
/// <param name="trainingIndicativePriceQuery">
/// The Catalog's answer to what a training usually costs, which a new draft starts from (ADR 0125).
/// </param>
/// <param name="trainingOffer">The Catalog's answer to whether a training is on offer.</param>
/// <param name="currentUserService">The caller, as a trainer.</param>
/// <param name="timeProvider">The clock, read once per use case.</param>
/// <param name="unitOfWork">The Scheduling context's own unit of work (ADR 0114).</param>
/// <param name="enrollmentRepository">Where a session's participants are read.</param>
/// <param name="accountNames">Where a participant's name is read.</param>
/// <param name="attendanceSheets">Open sheets to restore after a mistaken exclusion.</param>
/// <param name="titles">Names the session on the document.</param>
/// <param name="exclusions">Reads refunds for a roster page.</param>
public sealed class TrainingSessionApplicationService(
    ITrainingSessionRepository trainingSessionRepository,
    ITrainerCalendarRepository trainerCalendarRepository,
    ITrainingOwnerQuery trainingOwnerQuery,
    ITrainingIndicativePriceQuery trainingIndicativePriceQuery,
    ITrainingOffer trainingOffer,
    ICurrentUserService currentUserService,
    TimeProvider timeProvider,
    ISchedulingUnitOfWork unitOfWork,
    IEnrollmentRepository enrollmentRepository,
    IAccountNameStore accountNames,
    IAttendanceSheetRepository attendanceSheets,
    ITrainingTitleQuery titles,
    IExclusionRefundQuery exclusions)
    : ITrainingSessionApplicationService
{
    /// <inheritdoc />
    public async Task<Result<Guid>> CreateAsync(
        TrainingSessionCreationRequest request,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);

        var trainingSessionId = TrainingSessionId.Generate();

        var startResult = await OwnTrainingSessionChange.StartDraftAsync(
            trainingSessionRepository,
            trainingOwnerQuery,
            trainingIndicativePriceQuery,
            unitOfWork,
            TrainerId.Create(currentUserService.TrainerId),
            trainingSessionId.Value,
            request.TrainingId,
            cancellationToken);

        return startResult.Match(() => Result<Guid>.Success(trainingSessionId.Value), Result<Guid>.Failure);
    }

    /// <inheritdoc />
    public async Task<Result<TrainingSessionDto>> GetByIdAsync(
        Guid trainingSessionId,
        CancellationToken cancellationToken = default)
    {
        var trainingSession = await OwnTrainingSessionChange.FindOwnAsync(
            trainingSessionRepository, TrainerId.Create(currentUserService.TrainerId), trainingSessionId, cancellationToken);

        if (trainingSession is null)
        {
            return Result<TrainingSessionDto>.Failure(ErrorCodes.NotFound, SessionNotFound(trainingSessionId));
        }

        var (reconfirmed, pending) = await enrollmentRepository.CountRepliesAsync(
            trainingSession.Id, trainingSession.FirstScheduleId, cancellationToken);
        return Result<TrainingSessionDto>.Success(trainingSession.ToDto(timeProvider.GetUtcNow()) with
        {
            ReconfirmedCount = reconfirmed,
            PendingCount = pending
        });
    }

    /// <inheritdoc />
    public async Task<PagedResult<TrainingSessionDto>> GetByTrainingAsync(
        Guid trainingId,
        PageRequest paging,
        CancellationToken cancellationToken = default)
    {
        var page = await trainingSessionRepository.GetPageByTrainingAndTrainerAsync(
            TrainingId.Create(trainingId), TrainerId.Create(currentUserService.TrainerId), paging, cancellationToken);

        var now = timeProvider.GetUtcNow();
        return page.Map(session => session.ToDto(now));
    }

    /// <inheritdoc />
    public Task<Result> ExcludeEnrollmentAsync(
        Guid trainingSessionId,
        Guid enrollmentId,
        string motive,
        string? explanation,
        CancellationToken cancellationToken = default)
        => EnrollmentDiscipline.ExcludeAsync(
            trainingSessionRepository, enrollmentRepository, unitOfWork, currentUserService, timeProvider,
            trainingSessionId, enrollmentId, motive, explanation, cancellationToken);

    /// <inheritdoc />
    public Task<Result> RecordReprimandAsync(
        Guid trainingSessionId,
        Guid enrollmentId,
        string severity,
        string justification,
        CancellationToken cancellationToken = default)
        => EnrollmentDiscipline.RecordReprimandAsync(
            trainingSessionRepository, enrollmentRepository, unitOfWork, currentUserService, timeProvider,
            trainingSessionId, enrollmentId, severity, justification, cancellationToken);

    /// <inheritdoc />
    public Task<Result> RecordExclusionDocumentAsync(
        Guid trainingSessionId,
        Guid enrollmentId,
        string action,
        CancellationToken cancellationToken = default)
        => EnrollmentDiscipline.RecordExclusionDocumentAsync(
            trainingSessionRepository, enrollmentRepository, unitOfWork, currentUserService, timeProvider,
            trainingSessionId, enrollmentId, action, cancellationToken);

    /// <inheritdoc />
    public Task<Result> CorrectReprimandAsync(
        Guid trainingSessionId,
        Guid enrollmentId,
        int index,
        string justification,
        CancellationToken cancellationToken = default)
        => EnrollmentDiscipline.CorrectReprimandAsync(
            trainingSessionRepository, enrollmentRepository, unitOfWork, currentUserService, timeProvider,
            trainingSessionId, enrollmentId, index, justification, cancellationToken);

    /// <inheritdoc />
    public Task<Result> ReinstateEnrollmentAsync(
        Guid trainingSessionId,
        Guid enrollmentId,
        string justification,
        CancellationToken cancellationToken = default)
        => EnrollmentDiscipline.ReinstateAsync(
            trainingSessionRepository, enrollmentRepository, attendanceSheets, unitOfWork, currentUserService, timeProvider,
            trainingSessionId, enrollmentId, justification, cancellationToken);

    /// <inheritdoc />
    public Task<Result> DecideBreakAsync(
        Guid trainingSessionId,
        Guid enrollmentId,
        DateTimeOffset requestedAt,
        bool approved,
        CancellationToken cancellationToken = default)
        => ParticipationBreakChange.DecideAsync(
            trainingSessionRepository, enrollmentRepository, unitOfWork, TrainerId.Create(currentUserService.TrainerId),
            trainingSessionId, enrollmentId, requestedAt, approved, timeProvider.GetUtcNow(), cancellationToken);

    /// <inheritdoc />
    public Task<Result> RefuseEnrollmentAsync(
        Guid trainingSessionId,
        Guid enrollmentId,
        string motive,
        string? explanation,
        CancellationToken cancellationToken = default)
        => EnrollmentChange.RefuseAsync(
            trainingSessionRepository, enrollmentRepository, unitOfWork, TrainerId.Create(currentUserService.TrainerId),
            trainingSessionId, enrollmentId, motive, explanation, timeProvider, cancellationToken);

    /// <inheritdoc />
    public async Task<Result<PagedResult<SessionParticipantDto>>> GetParticipantsAsync(
        Guid trainingSessionId,
        PageRequest paging,
        CancellationToken cancellationToken = default)
    {
        var now = timeProvider.GetUtcNow();
        var trainer = TrainerId.Create(currentUserService.TrainerId);
        var trainingSession = await OwnTrainingSessionChange.FindForDisciplineAsync(
            trainingSessionRepository, trainer, false, trainingSessionId, now, cancellationToken);

        if (trainingSession is null)
        {
            return Result<PagedResult<SessionParticipantDto>>.Failure(ErrorCodes.NotFound, SessionNotFound(trainingSessionId));
        }

        var enrollments = await enrollmentRepository.GetParticipantPageBySessionAsync(
            trainingSession.Id, paging, now, cancellationToken);

        return Result<PagedResult<SessionParticipantDto>>.Success(
            await enrollments.ToParticipantsAsync(accountNames, trainingSession, trainer, titles, exclusions, now, cancellationToken));
    }

    /// <inheritdoc />
    public async Task<OccurrencePreviewDto?> GetOccurrencePreviewAsync(
        Guid trainingSessionId,
        OccurrencePreviewRequest request,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);

        var trainerId = TrainerId.Create(currentUserService.TrainerId);
        var session = await OwnTrainingSessionChange.FindOwnAsync(
            trainingSessionRepository, trainerId, trainingSessionId, cancellationToken);
        if (session is null)
        {
            return null;
        }

        var calendar = await trainerCalendarRepository.GetByTrainerIdAsync(trainerId, cancellationToken);
        return request.Preview(calendar?.Commitments ?? [], calendar?.Unavailabilities ?? [], session.Delivery?.Location?.Address);
    }

    /// <inheritdoc />
    public Task<Result> AddOccurrencesAsync(
        Guid trainingSessionId,
        OccurrenceSelectionRequest request,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);

        var schedules = request.ResolveSchedules();
        var now = timeProvider.GetUtcNow();
        return OwnTrainingSessionChange.DecideWithTheCalendarAsync(
            trainingSessionRepository, trainerCalendarRepository, unitOfWork,
            TrainerId.Create(currentUserService.TrainerId), trainingSessionId,
            (session, calendar) => TrainingSessionPlanningDomainService.AddOccurrences(
                session, calendar, schedules, now),
            RoomReservation.ForSelection(schedules),
            (UserId.Create(currentUserService.UserId), attended => MemberCommitments.CheckSelection(schedules, attended)),
            cancellationToken);
    }

    /// <inheritdoc />
    public async Task<Result<Guid>> PlanOccurrenceAsync(
        Guid trainingSessionId,
        TrainingOccurrencePlanningRequest request,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);

        var now = timeProvider.GetUtcNow();
        var occurrenceId = TrainingOccurrenceId.Generate();

        return await OccurrenceSchedule.CreateInBrusselsTime(request.Day, request.StartsAt, request.EndsAt).MatchAsync(
            async schedule => (await OwnTrainingSessionChange.ActWithTheCalendarAsync(
                    trainingSessionRepository,
                    trainerCalendarRepository,
                    unitOfWork,
                    TrainerId.Create(currentUserService.TrainerId),
                    trainingSessionId,
                    (trainingSession, trainerCalendar) => TrainingSessionPlanningDomainService.PlanOccurrence(
                        trainingSession, trainerCalendar, occurrenceId, schedule, now),
                    RoomReservation.ForDate(schedule),
                    (UserId.Create(currentUserService.UserId), attended => MemberCommitments.Check([schedule], attended)),
                    cancellationToken))
                .Match(_ => Result<Guid>.Success(occurrenceId.Value), Result<Guid>.Failure),
            Result<Guid>.FailureAsync);
    }

    /// <inheritdoc />
    public async Task<Result> ChangeDeliveryAsync(
        Guid trainingSessionId,
        TrainingSessionDeliveryRequest request,
        byte[] expectedVersion,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);

        var deliveryResult = DeliveryConfigurationFactory.Create(
            request.Mode, request.Place, request.OnsiteCapacity, request.RemoteRoom);
        var now = timeProvider.GetUtcNow();
        return await EditWithTheCalendarAsync(
            trainingSessionId,
            expectedVersion,
            (trainingSession, trainerCalendar) => deliveryResult.Match(
                delivery => TrainingSessionPlanningDomainService.ChangeDelivery(
                    trainingSession, trainerCalendar, delivery, now), Result.Failure),
            RoomReservation.ForDelivery(deliveryResult),
            attendance: null,
            cancellationToken);
    }

    /// <inheritdoc />
    public async Task<Result> ChangeEnrollmentPeriodAsync(
        Guid trainingSessionId,
        TrainingSessionEnrollmentPeriodRequest request,
        byte[] expectedVersion,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);

        var now = timeProvider.GetUtcNow();

        return await ChangeAsync(
            trainingSessionId,
            expectedVersion,
            trainingSession => EnrollmentPeriod
                .CreateInBrusselsTime(request.OpensOn, request.OpensAt, request.ClosesOn, request.ClosesAt)
                .Match(period => trainingSession.ChangeEnrollmentPeriod(period, now), Result.Failure),
            cancellationToken);
    }

    /// <inheritdoc />
    public async Task<Result> ChangeMinimumParticipantsAsync(
        Guid trainingSessionId,
        int minimumParticipants,
        byte[] expectedVersion,
        CancellationToken cancellationToken = default)
        => await ChangeAsync(
            trainingSessionId,
            expectedVersion,
            trainingSession => MinimumParticipants
                .Create(minimumParticipants)
                .Match(trainingSession.ChangeMinimumParticipants, Result.Failure),
            cancellationToken);

    /// <inheritdoc />
    public async Task<Result> ChangePriceAsync(
        Guid trainingSessionId,
        TrainingSessionPriceRequest request,
        byte[] expectedVersion,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);

        return await ChangeAsync(
            trainingSessionId,
            expectedVersion,
            trainingSession => Price
                .Create(request.AmountExcludingVat, request.VatRate)
                .Match(trainingSession.ChangePrice, Result.Failure),
            cancellationToken);
    }

    /// <inheritdoc />
    public async Task<Result> PublishAsync(Guid trainingSessionId, CancellationToken cancellationToken = default)
    {
        var now = timeProvider.GetUtcNow();

        return await OwnTrainingSessionChange.PublishAsync(
            trainingSessionRepository,
            trainerCalendarRepository,
            unitOfWork,
            TrainerId.Create(currentUserService.TrainerId),
            trainingSessionId,
            UserId.Create(currentUserService.UserId),
            trainingOffer,
            now,
            cancellationToken);
    }

    /// <inheritdoc />
    public Task<Result> InviteAfterCloseAsync(Guid trainingSessionId, LateInvitationRequest request,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);
        var now = timeProvider.GetUtcNow();
        return ActAsync(trainingSessionId, session => request.ApplyAsync(session, now), cancellationToken);
    }

    /// <inheritdoc />
    public async Task<Result> UnpublishAsync(Guid trainingSessionId, CancellationToken cancellationToken = default)
    {
        var now = timeProvider.GetUtcNow();

        return await ActAsync(
            trainingSessionId,
            trainingSession => Task.FromResult(trainingSession.Unpublish(now)),
            cancellationToken);
    }

    /// <inheritdoc />
    public async Task<Result> DiscardAsync(Guid trainingSessionId, CancellationToken cancellationToken = default)
        => await DecideAsync(trainingSessionId, TrainingSessionPlanningDomainService.Discard, cancellationToken);

    /// <inheritdoc />
    public async Task<Result> CancelAsync(
        Guid trainingSessionId,
        TrainingSessionCancellationRequest request,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);

        var cancellationResult = SessionCancellationFactory.ByTheTrainer(
            request.Cause, request.Note, UserId.Create(currentUserService.UserId), timeProvider.GetUtcNow());

        return await cancellationResult.MatchAsync(
            async decided => await DecideAsync(
                trainingSessionId,
                (trainingSession, trainerCalendar) =>
                    TrainingSessionPlanningDomainService.Cancel(trainingSession, trainerCalendar, decided),
                cancellationToken),
            Result.FailureAsync);
    }

    /// <inheritdoc />
    public async Task<Result> ChangeOccurrenceScheduleAsync(
        Guid trainingSessionId,
        Guid trainingOccurrenceId,
        TrainingOccurrencePlanningRequest request,
        byte[] expectedVersion,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);

        var now = timeProvider.GetUtcNow();

        return await OccurrenceSchedule.CreateInBrusselsTime(request.Day, request.StartsAt, request.EndsAt).MatchAsync(
            async schedule => await EditWithTheCalendarAsync(
                trainingSessionId,
                expectedVersion,
                (trainingSession, trainerCalendar) => TrainingSessionPlanningDomainService.ChangeOccurrenceSchedule(
                    trainingSession, trainerCalendar, TrainingOccurrenceId.Create(trainingOccurrenceId), schedule, now),
                RoomReservation.ForDate(schedule, TrainingOccurrenceId.Create(trainingOccurrenceId)),
                (UserId.Create(currentUserService.UserId), attended => MemberCommitments.Check([schedule], attended)),
                cancellationToken),
            Result.FailureAsync);
    }

    /// <inheritdoc />
    public async Task<Result> RemoveOccurrenceAsync(
        Guid trainingSessionId,
        Guid trainingOccurrenceId,
        byte[] expectedVersion,
        CancellationToken cancellationToken = default)
    {
        var now = timeProvider.GetUtcNow();

        return await EditWithTheCalendarAsync(
            trainingSessionId,
            expectedVersion,
            (trainingSession, trainerCalendar) => TrainingSessionPlanningDomainService.RemoveOccurrence(
                trainingSession, trainerCalendar, TrainingOccurrenceId.Create(trainingOccurrenceId), now),
            room: null,
            attendance: null,
            cancellationToken);
    }

    /// <inheritdoc />
    public async Task<Result> RescheduleOccurrenceAsync(
        Guid trainingSessionId,
        Guid trainingOccurrenceId,
        TrainingOccurrenceRescheduleRequest request,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);

        var now = timeProvider.GetUtcNow();
        var rescheduledBy = UserId.Create(currentUserService.UserId);

        return await RequestedReschedule
            .Create(request.Day, request.StartsAt, request.EndsAt, request.Reason, request.Note)
            .MatchAsync(
                async reschedule => await OwnTrainingSessionChange.RescheduleAsync(
                    trainingSessionRepository, trainerCalendarRepository, unitOfWork,
                    TrainerId.Create(currentUserService.TrainerId),
                    trainingSessionId, TrainingOccurrenceId.Create(trainingOccurrenceId), rescheduledBy,
                    reschedule, now, cancellationToken),
                Result.FailureAsync);
    }

    /// <summary>
    /// Applies one change of a session's own description, on the version the caller read, and
    /// answers whether it was saved: the caller reads the session back if it needs it (ADR 0129).
    /// </summary>
    private async Task<Result> ChangeAsync(
        Guid trainingSessionId,
        byte[] expectedVersion,
        Func<TrainingSession, Result> change,
        CancellationToken cancellationToken)
    {
        var changeResult = await OwnTrainingSessionChange.EditAsync(
            trainingSessionRepository,
            unitOfWork,
            TrainerId.Create(currentUserService.TrainerId),
            trainingSessionId,
            expectedVersion,
            change,
            cancellationToken);

        return changeResult.Match(_ => Result.Success(), Result.Failure);
    }

    private Task<Result> DecideAsync(
        Guid trainingSessionId,
        Func<TrainingSession, TrainerCalendar, Result> decide,
        CancellationToken cancellationToken)
        => OwnTrainingSessionChange.DecideWithTheCalendarAsync(
            trainingSessionRepository,
            trainerCalendarRepository,
            unitOfWork,
            TrainerId.Create(currentUserService.TrainerId),
            trainingSessionId,
            decide,
            cancellationToken: cancellationToken);

    private async Task<Result> EditWithTheCalendarAsync(
        Guid trainingSessionId,
        byte[] expectedVersion,
        Func<TrainingSession, TrainerCalendar, Result> edit,
        RoomReservation? room,
        (UserId Account, Func<IReadOnlyList<OccurrenceSchedule>, Result> Check)? attendance,
        CancellationToken cancellationToken)
    {
        var editResult = await OwnTrainingSessionChange.EditWithTheCalendarAsync(
            trainingSessionRepository,
            trainerCalendarRepository,
            unitOfWork,
            TrainerId.Create(currentUserService.TrainerId),
            trainingSessionId,
            expectedVersion,
            edit,
            room,
            attendance,
            cancellationToken);

        return editResult.Match(_ => Result.Success(), Result.Failure);
    }

    private async Task<Result> ActAsync(
        Guid trainingSessionId,
        Func<TrainingSession, Task<Result>> action,
        CancellationToken cancellationToken)
    {
        var actionResult = await OwnTrainingSessionChange.ActAsync(
            trainingSessionRepository,
            unitOfWork,
            TrainerId.Create(currentUserService.TrainerId),
            trainingSessionId,
            action,
            cancellationToken);

        return actionResult.Match(_ => Result.Success(), Result.Failure);
    }

    private static ErrorSentence SessionNotFound(Guid trainingSessionId)
        => $"Training session with id `{trainingSessionId}` not found.";
}
