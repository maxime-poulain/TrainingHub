using TrainingHub.Shared;
using TrainingHub.Shared.Application.Queries;
using TrainingHub.Shared.Common;
using TrainingHub.Shared.Common.Errors;
using TrainingHub.Shared.Common.Results;
using TrainingHub.Shared.Scheduling.Application.Changes;
using TrainingHub.Shared.Scheduling.Application.Dtos.TrainingSessions;
using TrainingHub.Shared.Scheduling.Application.Factories;
using TrainingHub.Shared.Scheduling.Application.Projections;
using TrainingHub.Shared.Scheduling.Domain;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.TrainerCalendarAggregate;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.TrainingSessionAggregate;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.TrainingSessionAggregate.ValueObjects;

namespace TrainingHub.DDD.Scheduling.Application.Services.TrainingSessionServices;

/// <summary>
/// The use cases of a training session in the layered stack.
/// </summary>
public interface ITrainingSessionApplicationService
{
    /// <summary>
    /// Starts a session for a training the caller owns, as a draft.
    /// </summary>
    /// <param name="request">The training the session will deliver.</param>
    /// <param name="cancellationToken">A token to cancel the use case.</param>
    /// <returns>The draft, or <see cref="ErrorCodes.NotFound"/> when the caller owns no such training.</returns>
    Task<Result<TrainingSessionDto>> CreateAsync(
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
    /// Plans an occurrence of a session and commits its trainer to it, in one transaction.
    /// </summary>
    /// <param name="trainingSessionId">The session the occurrence is added to.</param>
    /// <param name="request">When the occurrence takes place, in Brussels local time.</param>
    /// <param name="cancellationToken">A token to cancel the use case.</param>
    /// <returns>The planned occurrence, or the rule of the session or of the calendar that refused it.</returns>
    Task<Result<TrainingOccurrenceDto>> PlanOccurrenceAsync(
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
    /// The session as it now stands, <see cref="ErrorCodes.NotFound"/> when the caller has no such
    /// session, <see cref="ErrorCodes.ConcurrencyConflict"/> when it changed since it was read, or
    /// every rule that refused the delivery.
    /// </returns>
    Task<Result<TrainingSessionDto>> ChangeDeliveryAsync(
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
    /// <returns>
    /// The session as it now stands, or the outcome <see cref="ChangeDeliveryAsync"/> describes.
    /// </returns>
    Task<Result<TrainingSessionDto>> ChangeEnrollmentPeriodAsync(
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
    /// <returns>
    /// The session as it now stands, or the outcome <see cref="ChangeDeliveryAsync"/> describes.
    /// </returns>
    Task<Result<TrainingSessionDto>> ChangeMinimumParticipantsAsync(
        Guid trainingSessionId,
        int minimumParticipants,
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
    /// Takes one of the caller's published sessions back to a draft, while nobody is enrolled.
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
    /// <remarks>Allowed until somebody enrolls; after that a move is a reschedule.</remarks>
    /// <param name="trainingSessionId">The session.</param>
    /// <param name="trainingOccurrenceId">The occurrence to move.</param>
    /// <param name="request">The new day and hours, in Brussels.</param>
    /// <param name="expectedVersion">The version the caller read, from <c>If-Match</c>.</param>
    /// <param name="cancellationToken">A token to cancel the use case.</param>
    /// <returns>
    /// The session as saved; <see cref="ErrorCodes.NotFound"/> when the caller has no such session;
    /// <see cref="ErrorCodes.ConcurrencyConflict"/> when it is no longer at the version they read;
    /// or what the session or the calendar refused.
    /// </returns>
    Task<Result<TrainingSessionDto>> ChangeOccurrenceScheduleAsync(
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
    Task<Result<TrainingSessionDto>> RemoveOccurrenceAsync(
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
/// same thing: not a training a session can be started for.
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
/// builds the change and maps the session it answers.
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
/// <param name="trainingOffer">The Catalog's answer to whether a training is on offer.</param>
/// <param name="currentUserService">The caller, as a trainer.</param>
/// <param name="timeProvider">The clock, read once per use case.</param>
/// <param name="unitOfWork">The Scheduling context's own unit of work (ADR 0114).</param>
public sealed class TrainingSessionApplicationService(
    ITrainingSessionRepository trainingSessionRepository,
    ITrainerCalendarRepository trainerCalendarRepository,
    ITrainingOwnerQuery trainingOwnerQuery,
    ITrainingOffer trainingOffer,
    ICurrentUserService currentUserService,
    TimeProvider timeProvider,
    ISchedulingUnitOfWork unitOfWork)
    : ITrainingSessionApplicationService
{
    /// <inheritdoc />
    public async Task<Result<TrainingSessionDto>> CreateAsync(
        TrainingSessionCreationRequest request,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);

        var trainerId = TrainerId.Create(currentUserService.TrainerId);
        var ownerId = await trainingOwnerQuery.GetOwnerIdAsync(request.TrainingId, cancellationToken);

        // No owner at all and another owner are the same refusal: no answer tells them apart.
        if (ownerId != trainerId.Value)
        {
            return Result<TrainingSessionDto>.Failure(
                ErrorCodes.NotFound,
                $"Training with id `{request.TrainingId}` not found.");
        }

        var trainingSession = TrainingSession.CreateDraft(
            TrainingSessionId.Generate(),
            TrainingId.Create(request.TrainingId),
            trainerId);

        trainingSessionRepository.Add(trainingSession);
        await unitOfWork.SaveChangesAsync(cancellationToken);

        return Result<TrainingSessionDto>.Success(trainingSession.ToDto());
    }

    /// <inheritdoc />
    public async Task<Result<TrainingSessionDto>> GetByIdAsync(
        Guid trainingSessionId,
        CancellationToken cancellationToken = default)
    {
        var trainingSession = await GetOwnSessionAsync(trainingSessionId, cancellationToken);

        return trainingSession is null
            ? Result<TrainingSessionDto>.Failure(ErrorCodes.NotFound, SessionNotFound(trainingSessionId))
            : Result<TrainingSessionDto>.Success(trainingSession.ToDto());
    }

    /// <inheritdoc />
    public async Task<Result<TrainingOccurrenceDto>> PlanOccurrenceAsync(
        Guid trainingSessionId,
        TrainingOccurrencePlanningRequest request,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);

        var now = timeProvider.GetUtcNow();

        var trainingSession = await GetOwnSessionAsync(trainingSessionId, cancellationToken);
        if (trainingSession is null)
        {
            return Result<TrainingOccurrenceDto>.Failure(ErrorCodes.NotFound, SessionNotFound(trainingSessionId));
        }

        var scheduleResult = OccurrenceSchedule.CreateInBrusselsTime(request.Day, request.StartsAt, request.EndsAt);

        return await scheduleResult.MatchAsync(
            async schedule => await PlanAsync(trainingSession, schedule, now, cancellationToken),
            Result<TrainingOccurrenceDto>.FailureAsync);
    }

    /// <inheritdoc />
    public async Task<Result<TrainingSessionDto>> ChangeDeliveryAsync(
        Guid trainingSessionId,
        TrainingSessionDeliveryRequest request,
        byte[] expectedVersion,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);

        return await ChangeAsync(
            trainingSessionId,
            expectedVersion,
            trainingSession => DeliveryConfigurationFactory
                .Create(request.Mode, request.Place, request.OnsiteCapacity, request.RemoteRoom, request.RemoteCapacity)
                .Match(trainingSession.ChangeDelivery, Result.Failure),
            cancellationToken);
    }

    /// <inheritdoc />
    public async Task<Result<TrainingSessionDto>> ChangeEnrollmentPeriodAsync(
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
    public async Task<Result<TrainingSessionDto>> ChangeMinimumParticipantsAsync(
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
    public async Task<Result> PublishAsync(Guid trainingSessionId, CancellationToken cancellationToken = default)
    {
        var now = timeProvider.GetUtcNow();

        return await ActAsync(
            trainingSessionId,
            trainingSession => trainingSession.PublishAsync(trainingOffer, now, cancellationToken),
            cancellationToken);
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

        var cancellation = SessionCancellationFactory.ByTheTrainer(
            request.Cause, request.Note, UserId.Create(currentUserService.UserId), timeProvider.GetUtcNow());

        return await cancellation.MatchAsync(
            async decided => await DecideAsync(
                trainingSessionId,
                (trainingSession, trainerCalendar) =>
                    TrainingSessionPlanningDomainService.Cancel(trainingSession, trainerCalendar, decided),
                cancellationToken),
            Result.FailureAsync);
    }

    /// <inheritdoc />
    public async Task<Result<TrainingSessionDto>> ChangeOccurrenceScheduleAsync(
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
                cancellationToken),
            Result<TrainingSessionDto>.FailureAsync);
    }

    /// <inheritdoc />
    public async Task<Result<TrainingSessionDto>> RemoveOccurrenceAsync(
        Guid trainingSessionId,
        Guid trainingOccurrenceId,
        byte[] expectedVersion,
        CancellationToken cancellationToken = default)
        => await EditWithTheCalendarAsync(
            trainingSessionId,
            expectedVersion,
            (trainingSession, trainerCalendar) => TrainingSessionPlanningDomainService.RemoveOccurrence(
                trainingSession, trainerCalendar, TrainingOccurrenceId.Create(trainingOccurrenceId)),
            cancellationToken);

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
                async reschedule => await DecideAsync(
                    trainingSessionId,
                    (trainingSession, trainerCalendar) => reschedule.ApplyTo(
                        trainingSession, trainerCalendar, TrainingOccurrenceId.Create(trainingOccurrenceId), rescheduledBy, now),
                    cancellationToken),
                Result.FailureAsync);
    }

    /// <summary>
    /// Applies one change of a session's own description, on the version the caller read, and
    /// answers the session as saved.
    /// </summary>
    private async Task<Result<TrainingSessionDto>> ChangeAsync(
        Guid trainingSessionId,
        byte[] expectedVersion,
        Func<TrainingSession, Result> change,
        CancellationToken cancellationToken)
    {
        var changed = await OwnTrainingSessionChange.EditAsync(
            trainingSessionRepository,
            unitOfWork,
            TrainerId.Create(currentUserService.TrainerId),
            trainingSessionId,
            expectedVersion,
            change,
            cancellationToken);

        return changed.Bind(trainingSession => Result<TrainingSessionDto>.Success(trainingSession.ToDto()));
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
            cancellationToken);

    private async Task<Result<TrainingSessionDto>> EditWithTheCalendarAsync(
        Guid trainingSessionId,
        byte[] expectedVersion,
        Func<TrainingSession, TrainerCalendar, Result> edit,
        CancellationToken cancellationToken)
    {
        var edited = await OwnTrainingSessionChange.EditWithTheCalendarAsync(
            trainingSessionRepository,
            trainerCalendarRepository,
            unitOfWork,
            TrainerId.Create(currentUserService.TrainerId),
            trainingSessionId,
            expectedVersion,
            edit,
            cancellationToken);

        return edited.Bind(trainingSession => Result<TrainingSessionDto>.Success(trainingSession.ToDto()));
    }

    private async Task<Result> ActAsync(
        Guid trainingSessionId,
        Func<TrainingSession, Task<Result>> action,
        CancellationToken cancellationToken)
    {
        var acted = await OwnTrainingSessionChange.ActAsync(
            trainingSessionRepository,
            unitOfWork,
            TrainerId.Create(currentUserService.TrainerId),
            trainingSessionId,
            action,
            cancellationToken);

        return acted.Match(_ => Result.Success(), Result.Failure);
    }

    private async Task<Result<TrainingOccurrenceDto>> PlanAsync(
        TrainingSession trainingSession,
        OccurrenceSchedule schedule,
        DateTimeOffset now,
        CancellationToken cancellationToken)
    {
        var occurrenceId = TrainingOccurrenceId.Generate();

        var existingCalendar = await trainerCalendarRepository.GetByTrainerIdAsync(
            trainingSession.TrainerId, cancellationToken);
        var trainerCalendar = existingCalendar ?? TrainerCalendar.OpenFor(trainingSession.TrainerId);

        var planned = TrainingSessionPlanningDomainService.ScheduleOccurrence(
            trainingSession, trainerCalendar, occurrenceId, schedule, now);

        return await planned.MatchAsync(
            async () =>
            {
                trainingSessionRepository.Update(trainingSession);

                if (existingCalendar is null)
                {
                    trainerCalendarRepository.Add(trainerCalendar);
                }
                else
                {
                    trainerCalendarRepository.Update(trainerCalendar);
                }

                try
                {
                    await unitOfWork.SaveChangesAsync(cancellationToken);
                }
                catch (Exception exception) when (exception is ConcurrencyConflictException or UniqueConstraintViolationException)
                {
                    // Another request changed the session or the calendar first, or opened the
                    // trainer's first calendar a moment earlier. Either way this one decided on
                    // a state that is gone, and nothing of it was written.
                    return Result<TrainingOccurrenceDto>.Failure(
                        ErrorCodes.ConcurrencyConflict,
                        "The session or its trainer's calendar changed while this occurrence was being planned. Try again.");
                }

                return Result<TrainingOccurrenceDto>.Success(
                    trainingSession.Occurrences.Single(occurrence => occurrence.Id == occurrenceId).ToDto());
            },
            Result<TrainingOccurrenceDto>.FailureAsync);
    }

    private async Task<TrainingSession?> GetOwnSessionAsync(Guid trainingSessionId, CancellationToken cancellationToken)
    {
        var trainingSession = await trainingSessionRepository.GetByIdAsync(
            TrainingSessionId.Create(trainingSessionId), cancellationToken);

        // A session that is somebody else's is not found rather than refused: a refusal would
        // confirm that the identifier names something real.
        return trainingSession is not null && trainingSession.TrainerId == TrainerId.Create(currentUserService.TrainerId)
            ? trainingSession
            : null;
    }

    private static string SessionNotFound(Guid trainingSessionId)
        => $"Training session with id `{trainingSessionId}` not found.";
}
