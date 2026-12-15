using TrainingHub.Shared.Common;
using TrainingHub.Shared.Common.Errors;
using TrainingHub.Shared.Common.Results;
using TrainingHub.Shared.Scheduling.Domain;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.TrainerCalendarAggregate;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.TrainingSessionAggregate;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.TrainingSessionAggregate.ValueObjects;

namespace TrainingHub.Shared.Scheduling.Application.Changes;

/// <summary>
/// One change a trainer makes to their own session, once for both stacks.
/// </summary>
/// <remarks>
/// <para>
/// Every such change is guarded the same way whatever it does: the session must be the caller's,
/// and a request that changed it in the meantime wins. Only the change itself differs, so it is the
/// one thing a caller hands in.
/// </para>
/// <para>
/// Two kinds, as ADR 0010 draws them. Describing a session — its delivery, its enrollment period,
/// its minimum of participants — is an edit of a copy the caller read, so
/// <see cref="EditAsync"/> also holds it to the version they sent in <c>If-Match</c>. Publishing
/// or unpublishing it is an action on the session rather than an edit of what it says, as it is for
/// a training, so <see cref="ActAsync"/> asks for no version: the session refuses by name an action
/// it has already undergone.
/// </para>
/// <para>
/// Each stack still owns its use cases — a method of the layered service, a command and its
/// handler — and builds the change from what it was sent. What is shared is the guard, so the two
/// stacks cannot drift in how they answer a session that is somebody else's or a version that is
/// gone. For those two kinds the session alone changes, so the trainer's calendar is not loaded.
/// </para>
/// <para>
/// A third kind gives hours back: canceling a session or discarding a draft frees its trainer's
/// calendar, through <c>TrainingSessionPlanningDomainService</c> (ADR 0117), so
/// <see cref="DecideWithTheCalendarAsync"/> loads the calendar too, and deletes a draft the
/// decision discarded. Like an action, it asks for no version.
/// </para>
/// </remarks>
public static class OwnTrainingSessionChange
{
    private const string SessionChanged =
        "The training session was changed by another request since it was read. Read it again before changing it.";

    /// <summary>
    /// Applies an edit to the caller's session and saves it, if it is still at the version they
    /// read.
    /// </summary>
    /// <param name="trainingSessionRepository">Where the session is loaded and staged.</param>
    /// <param name="unitOfWork">The Scheduling context's own unit of work (ADR 0114).</param>
    /// <param name="trainerId">The caller, who must be the session's trainer.</param>
    /// <param name="trainingSessionId">The session to change.</param>
    /// <param name="expectedVersion">The version the caller read, from <c>If-Match</c>.</param>
    /// <param name="edit">The edit, asked of the session itself.</param>
    /// <param name="cancellationToken">A token to cancel the change.</param>
    /// <returns>
    /// The session as saved; <see cref="ErrorCodes.NotFound"/> when the caller has no such session;
    /// <see cref="ErrorCodes.ConcurrencyConflict"/> when it is no longer at the version they read;
    /// or what the session refused, in which case nothing is written.
    /// </returns>
    public static Task<Result<TrainingSession>> EditAsync(
        ITrainingSessionRepository trainingSessionRepository,
        ISchedulingUnitOfWork unitOfWork,
        TrainerId trainerId,
        Guid trainingSessionId,
        byte[] expectedVersion,
        Func<TrainingSession, Result> edit,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(expectedVersion);
        ArgumentNullException.ThrowIfNull(edit);

        return ChangeAsync(
            trainingSessionRepository,
            unitOfWork,
            trainerId,
            trainingSessionId,
            expectedVersion,
            trainingSession => Task.FromResult(edit(trainingSession)),
            cancellationToken);
    }

    /// <summary>
    /// Applies an action to the caller's session and saves it, whatever version it is at.
    /// </summary>
    /// <param name="trainingSessionRepository">Where the session is loaded and staged.</param>
    /// <param name="unitOfWork">The Scheduling context's own unit of work (ADR 0114).</param>
    /// <param name="trainerId">The caller, who must be the session's trainer.</param>
    /// <param name="trainingSessionId">The session to act on.</param>
    /// <param name="action">The action, asked of the session itself.</param>
    /// <param name="cancellationToken">A token to cancel the change.</param>
    /// <returns>
    /// The session as saved; <see cref="ErrorCodes.NotFound"/> when the caller has no such session;
    /// <see cref="ErrorCodes.ConcurrencyConflict"/> when another request changed it first; or what
    /// the session refused, in which case nothing is written.
    /// </returns>
    public static Task<Result<TrainingSession>> ActAsync(
        ITrainingSessionRepository trainingSessionRepository,
        ISchedulingUnitOfWork unitOfWork,
        TrainerId trainerId,
        Guid trainingSessionId,
        Func<TrainingSession, Task<Result>> action,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(action);

        return ChangeAsync(
            trainingSessionRepository,
            unitOfWork,
            trainerId,
            trainingSessionId,
            expectedVersion: null,
            action,
            cancellationToken);
    }

    /// <summary>
    /// Asks the domain for a decision about the caller's session and its trainer's calendar, and
    /// saves both.
    /// </summary>
    /// <param name="trainingSessionRepository">Where the session is loaded and staged.</param>
    /// <param name="trainerCalendarRepository">Where the trainer's calendar is loaded and staged.</param>
    /// <param name="unitOfWork">The Scheduling context's own unit of work (ADR 0114).</param>
    /// <param name="trainerId">The caller, who must be the session's trainer.</param>
    /// <param name="trainingSessionId">The session to decide about.</param>
    /// <param name="decide">The decision, asked of the domain service with both aggregates.</param>
    /// <param name="cancellationToken">A token to cancel the change.</param>
    /// <returns>
    /// Success; <see cref="ErrorCodes.NotFound"/> when the caller has no such session;
    /// <see cref="ErrorCodes.ConcurrencyConflict"/> when the session or the calendar changed since
    /// they were read; or what the domain refused, in which case nothing is written.
    /// </returns>
    public static async Task<Result> DecideWithTheCalendarAsync(
        ITrainingSessionRepository trainingSessionRepository,
        ITrainerCalendarRepository trainerCalendarRepository,
        ISchedulingUnitOfWork unitOfWork,
        TrainerId trainerId,
        Guid trainingSessionId,
        Func<TrainingSession, TrainerCalendar, Result> decide,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(trainingSessionRepository);
        ArgumentNullException.ThrowIfNull(trainerCalendarRepository);
        ArgumentNullException.ThrowIfNull(unitOfWork);
        ArgumentNullException.ThrowIfNull(decide);

        var trainingSession = await FindOwnAsync(trainingSessionRepository, trainerId, trainingSessionId, cancellationToken);
        if (trainingSession is null)
        {
            return Result.Failure(ErrorCodes.NotFound, NotFound(trainingSessionId));
        }

        // A session with no calendar holds no hours: a fresh one frees nothing and is not stored.
        var storedCalendar = await trainerCalendarRepository.GetByTrainerIdAsync(trainerId, cancellationToken);
        var trainerCalendar = storedCalendar ?? TrainerCalendar.OpenFor(trainerId);

        return await decide(trainingSession, trainerCalendar).MatchAsync(
            async () =>
            {
                if (trainingSession.Status == TrainingSessionStatus.Discarded)
                {
                    trainingSessionRepository.Delete(trainingSession);
                }
                else
                {
                    trainingSessionRepository.Update(trainingSession);
                }

                if (storedCalendar is not null)
                {
                    trainerCalendarRepository.Update(storedCalendar);
                }

                try
                {
                    await unitOfWork.SaveChangesAsync(cancellationToken);
                }
                catch (ConcurrencyConflictException)
                {
                    return Result.Failure(ErrorCodes.ConcurrencyConflict, SessionChanged);
                }

                return Result.Success();
            },
            Result.FailureAsync);
    }

    private static async Task<Result<TrainingSession>> ChangeAsync(
        ITrainingSessionRepository trainingSessionRepository,
        ISchedulingUnitOfWork unitOfWork,
        TrainerId trainerId,
        Guid trainingSessionId,
        byte[]? expectedVersion,
        Func<TrainingSession, Task<Result>> change,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(trainingSessionRepository);
        ArgumentNullException.ThrowIfNull(unitOfWork);

        var trainingSession = await FindOwnAsync(trainingSessionRepository, trainerId, trainingSessionId, cancellationToken);
        if (trainingSession is null)
        {
            return Result<TrainingSession>.Failure(ErrorCodes.NotFound, NotFound(trainingSessionId));
        }

        if (expectedVersion is not null && !trainingSession.IsAtVersion(expectedVersion))
        {
            return Result<TrainingSession>.Failure(ErrorCodes.ConcurrencyConflict, SessionChanged);
        }

        var changed = await change(trainingSession);

        return await changed.MatchAsync(
            async () =>
            {
                trainingSessionRepository.Update(trainingSession);

                try
                {
                    await unitOfWork.SaveChangesAsync(cancellationToken);
                }
                catch (ConcurrencyConflictException)
                {
                    // The version check above, when there is one, is the courtesy; the row version
                    // is the guard. A request that changed the session between the read and this
                    // save wins.
                    return Result<TrainingSession>.Failure(ErrorCodes.ConcurrencyConflict, SessionChanged);
                }

                return Result<TrainingSession>.Success(trainingSession);
            },
            Result<TrainingSession>.FailureAsync);
    }

    // A session that is somebody else's is not found rather than refused: a refusal would confirm
    // that the identifier names something real.
    private static async Task<TrainingSession?> FindOwnAsync(
        ITrainingSessionRepository trainingSessionRepository,
        TrainerId trainerId,
        Guid trainingSessionId,
        CancellationToken cancellationToken)
    {
        var trainingSession = await trainingSessionRepository.GetByIdAsync(
            TrainingSessionId.Create(trainingSessionId), cancellationToken);

        return trainingSession is not null && trainingSession.TrainerId == trainerId ? trainingSession : null;
    }

    private static string NotFound(Guid trainingSessionId) => $"Training session with id `{trainingSessionId}` not found.";
}
