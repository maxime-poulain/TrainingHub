using TrainingHub.Shared.Common;
using TrainingHub.Shared.Common.Errors;
using TrainingHub.Shared.Common.Results;
using TrainingHub.Shared.Scheduling.Domain;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.TrainingSessionAggregate;

namespace TrainingHub.Shared.Scheduling.Application.Edits;

/// <summary>
/// One change a trainer makes to their own session, on the version they read, once for both
/// stacks.
/// </summary>
/// <remarks>
/// <para>
/// Describing a session — its delivery, its enrollment period, its minimum of participants — is an
/// edit of a copy the caller read (ADR 0010), and every such edit is guarded the same way whatever
/// it changes: the session must be the caller's, it must still be at the version they read, and a
/// request that changed it between that check and the save wins. Only the change itself differs,
/// so it is the one thing a caller hands in.
/// </para>
/// <para>
/// Each stack still owns its use cases — a method of the layered service, a command and its
/// handler — and builds the change from what it was sent. What is shared is the guard, so the two
/// stacks cannot drift in how they answer a session that is somebody else's or a version that is
/// gone. The session alone changes, so the trainer's calendar is not loaded.
/// </para>
/// </remarks>
public static class OwnTrainingSessionEdit
{
    private const string SessionChanged =
        "The training session was changed by another request since it was read. Read it again before changing it.";

    /// <summary>
    /// Applies the change to the caller's session and saves it, if it is still at the version they
    /// read.
    /// </summary>
    /// <param name="trainingSessionRepository">Where the session is loaded and staged.</param>
    /// <param name="unitOfWork">The Scheduling context's own unit of work (ADR 0114).</param>
    /// <param name="trainerId">The caller, who must be the session's trainer.</param>
    /// <param name="trainingSessionId">The session to change.</param>
    /// <param name="expectedVersion">The version the caller read, from <c>If-Match</c>.</param>
    /// <param name="change">The change, asked of the session itself.</param>
    /// <param name="cancellationToken">A token to cancel the edit.</param>
    /// <returns>
    /// The session as saved; <see cref="ErrorCodes.NotFound"/> when the caller has no such session;
    /// <see cref="ErrorCodes.ConcurrencyConflict"/> when it is no longer at the version they read;
    /// or what the session refused, in which case nothing is written.
    /// </returns>
    public static async Task<Result<TrainingSession>> ApplyAsync(
        ITrainingSessionRepository trainingSessionRepository,
        ISchedulingUnitOfWork unitOfWork,
        UserId trainerId,
        Guid trainingSessionId,
        byte[] expectedVersion,
        Func<TrainingSession, Result> change,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(trainingSessionRepository);
        ArgumentNullException.ThrowIfNull(unitOfWork);
        ArgumentNullException.ThrowIfNull(expectedVersion);
        ArgumentNullException.ThrowIfNull(change);

        var trainingSession = await trainingSessionRepository.GetByIdAsync(
            TrainingSessionId.Create(trainingSessionId), cancellationToken);

        // A session that is somebody else's is not found rather than refused: a refusal would
        // confirm that the identifier names something real.
        if (trainingSession is null || trainingSession.TrainerId != trainerId)
        {
            return Result<TrainingSession>.Failure(
                ErrorCodes.NotFound,
                $"Training session with id `{trainingSessionId}` not found.");
        }

        if (!trainingSession.IsAtVersion(expectedVersion))
        {
            return Result<TrainingSession>.Failure(ErrorCodes.ConcurrencyConflict, SessionChanged);
        }

        return await change(trainingSession).MatchAsync(
            async () =>
            {
                trainingSessionRepository.Update(trainingSession);

                try
                {
                    await unitOfWork.SaveChangesAsync(cancellationToken);
                }
                catch (ConcurrencyConflictException)
                {
                    // The version check above is the courtesy; the row version is the guard. A
                    // request that changed the session between the read and this save wins.
                    return Result<TrainingSession>.Failure(ErrorCodes.ConcurrencyConflict, SessionChanged);
                }

                return Result<TrainingSession>.Success(trainingSession);
            },
            Result<TrainingSession>.FailureAsync);
    }
}
