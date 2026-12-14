using TrainingHub.Shared;
using TrainingHub.Shared.Application.Queries;
using TrainingHub.Shared.Common;
using TrainingHub.Shared.Common.Errors;
using TrainingHub.Shared.Common.Results;
using TrainingHub.Shared.Scheduling.Application.Dtos.TrainingSessions;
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
}

/// <summary>
/// Drives <see cref="TrainingSession"/> and the <see cref="TrainerCalendar"/> of its trainer.
/// </summary>
/// <remarks>
/// <para>
/// <b>The session's trainer is the account that owns the training.</b> That fact belongs to the
/// Training Catalog, which this context may not reference, so it is asked through
/// <see cref="ITrainingOwnerAccountQuery"/> (ADR 0116). A training that does not exist and a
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
/// </remarks>
/// <param name="trainingSessionRepository">Where sessions are loaded and staged.</param>
/// <param name="trainerCalendarRepository">Where the trainer's calendar is loaded and staged.</param>
/// <param name="trainingOwnerAccountQuery">The Catalog's answer to whose a training is.</param>
/// <param name="currentUserService">The caller's account.</param>
/// <param name="timeProvider">The clock, read once per use case.</param>
/// <param name="unitOfWork">The Scheduling context's own unit of work (ADR 0114).</param>
public sealed class TrainingSessionApplicationService(
    ITrainingSessionRepository trainingSessionRepository,
    ITrainerCalendarRepository trainerCalendarRepository,
    ITrainingOwnerAccountQuery trainingOwnerAccountQuery,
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

        var trainerId = UserId.Create(currentUserService.UserId);
        var ownerId = await trainingOwnerAccountQuery.GetOwnerAccountIdAsync(request.TrainingId, cancellationToken);

        if (ownerId is null || ownerId != trainerId)
        {
            return Result<TrainingSessionDto>.Failure(
                ErrorCodes.NotFound,
                $"Training with id `{request.TrainingId}` not found.");
        }

        var trainingSession = TrainingSession.CreateDraft(
            TrainingSessionId.Generate(),
            TrainingId.Create(request.TrainingId),
            ownerId);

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
        return trainingSession is not null && trainingSession.TrainerId == UserId.Create(currentUserService.UserId)
            ? trainingSession
            : null;
    }

    private static string SessionNotFound(Guid trainingSessionId)
        => $"Training session with id `{trainingSessionId}` not found.";
}
