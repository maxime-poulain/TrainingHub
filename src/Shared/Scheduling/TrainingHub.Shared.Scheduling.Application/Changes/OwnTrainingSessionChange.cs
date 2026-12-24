using TrainingHub.Shared.Application.Queries;
using TrainingHub.Shared.Common;
using TrainingHub.Shared.Common.Errors;
using TrainingHub.Shared.Common.Results;
using TrainingHub.Shared.Scheduling.Application.Factories;
using TrainingHub.Shared.Scheduling.Application.Projections;
using TrainingHub.Shared.Scheduling.Domain;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.TrainerCalendarAggregate;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.TrainingSessionAggregate;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.TrainingSessionAggregate.ValueObjects;

namespace TrainingHub.Shared.Scheduling.Application.Changes;

/// <summary>
/// One change a trainer makes to their own session, once for both stacks — and the one place that
/// decides whose session it is (ADR 0122).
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
/// A third kind changes the trainer's calendar with the session, through
/// <c>TrainingSessionPlanningDomainService</c> (ADR 0117), so it loads the calendar too, and
/// deletes a draft the decision discarded. Canceling a session, discarding a draft and
/// rescheduling an occurrence are actions, so <see cref="DecideWithTheCalendarAsync"/> asks for
/// no version; moving or removing an occurrence is an edit of what the session says, so
/// <see cref="EditWithTheCalendarAsync"/> holds it to the version the caller read.
/// </para>
/// <para>
/// Publishing and rescheduling also check that the trainer attends no other session at those hours,
/// under the lock their enrollments take (USR-17). Adding and moving an occurrence hand in the same
/// check as <c>attendance</c>. It binds a published session only (USR-18).
/// </para>
/// <para>
/// Whose a session is starts with its draft: <see cref="StartDraftAsync"/> gives it to the trainer
/// who owns its training, and to nobody else, under the identifier the caller chose (ADR 0129).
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
    /// <param name="room">The room reservation required by this change, if any.</param>
    /// <param name="attendance">
    /// The trainer's account, and how the proposed dates are held to the classes it attends. Checked
    /// only when the session is published, and omitted by a change that proposes no date.
    /// </param>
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
        RoomReservation? room = null,
        (UserId Account, Func<IReadOnlyList<OccurrenceSchedule>, Result> Check)? attendance = null,
        CancellationToken cancellationToken = default)
    {
        var decisionResult = await ActWithTheCalendarAsync(
            trainingSessionRepository,
            trainerCalendarRepository,
            unitOfWork,
            trainerId,
            trainingSessionId,
            decide,
            room,
            attendance,
            cancellationToken);

        return decisionResult.Match(_ => Result.Success(), Result.Failure);
    }

    /// <summary>
    /// Asks the domain for a decision about the caller's session and its trainer's calendar, saves
    /// both, and answers the session as saved — for a use case that reads back what it made, as
    /// planning an occurrence answers the occurrence.
    /// </summary>
    /// <param name="trainingSessionRepository">Where the session is loaded and staged.</param>
    /// <param name="trainerCalendarRepository">Where the trainer's calendar is loaded and staged.</param>
    /// <param name="unitOfWork">The Scheduling context's own unit of work (ADR 0114).</param>
    /// <param name="trainerId">The caller, who must be the session's trainer.</param>
    /// <param name="trainingSessionId">The session to decide about.</param>
    /// <param name="decide">The decision, asked of the domain service with both aggregates.</param>
    /// <param name="room">The room reservation required by this change, if any.</param>
    /// <param name="attendance">
    /// The trainer's account, and how the proposed dates are held to the classes it attends. Checked
    /// only when the session is published, and omitted by a change that proposes no date.
    /// </param>
    /// <param name="cancellationToken">A token to cancel the change.</param>
    /// <returns>The session as saved, or the outcomes <see cref="DecideWithTheCalendarAsync"/> describes.</returns>
    public static Task<Result<TrainingSession>> ActWithTheCalendarAsync(
        ITrainingSessionRepository trainingSessionRepository,
        ITrainerCalendarRepository trainerCalendarRepository,
        ISchedulingUnitOfWork unitOfWork,
        TrainerId trainerId,
        Guid trainingSessionId,
        Func<TrainingSession, TrainerCalendar, Result> decide,
        RoomReservation? room = null,
        (UserId Account, Func<IReadOnlyList<OccurrenceSchedule>, Result> Check)? attendance = null,
        CancellationToken cancellationToken = default)
        => ProposeAsync(
            trainingSessionRepository,
            trainerCalendarRepository,
            unitOfWork,
            trainerId,
            trainingSessionId,
            expectedVersion: null,
            decide,
            room,
            attendance,
            cancellationToken);

    /// <summary>
    /// Applies an edit to the caller's session and its trainer's calendar, and saves both, if the
    /// session is still at the version they read.
    /// </summary>
    /// <param name="trainingSessionRepository">Where the session is loaded and staged.</param>
    /// <param name="trainerCalendarRepository">Where the trainer's calendar is loaded and staged.</param>
    /// <param name="unitOfWork">The Scheduling context's own unit of work (ADR 0114).</param>
    /// <param name="trainerId">The caller, who must be the session's trainer.</param>
    /// <param name="trainingSessionId">The session to change.</param>
    /// <param name="expectedVersion">The version the caller read, from <c>If-Match</c>.</param>
    /// <param name="edit">The edit, asked of the domain service with both aggregates.</param>
    /// <param name="room">The room reservation required by this change, if any.</param>
    /// <param name="attendance">
    /// The trainer's account, and how the proposed dates are held to the classes it attends. Checked
    /// only when the session is published, and omitted by a change that proposes no date.
    /// </param>
    /// <param name="cancellationToken">A token to cancel the change.</param>
    /// <returns>
    /// The session as saved, or the outcomes <see cref="DecideWithTheCalendarAsync"/> describes,
    /// <see cref="ErrorCodes.ConcurrencyConflict"/> included when the session is no longer at the
    /// version the caller read.
    /// </returns>
    public static Task<Result<TrainingSession>> EditWithTheCalendarAsync(
        ITrainingSessionRepository trainingSessionRepository,
        ITrainerCalendarRepository trainerCalendarRepository,
        ISchedulingUnitOfWork unitOfWork,
        TrainerId trainerId,
        Guid trainingSessionId,
        byte[] expectedVersion,
        Func<TrainingSession, TrainerCalendar, Result> edit,
        RoomReservation? room = null,
        (UserId Account, Func<IReadOnlyList<OccurrenceSchedule>, Result> Check)? attendance = null,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(expectedVersion);

        return ProposeAsync(
            trainingSessionRepository,
            trainerCalendarRepository,
            unitOfWork,
            trainerId,
            trainingSessionId,
            expectedVersion,
            edit,
            room,
            attendance,
            cancellationToken);
    }

    /// <summary>Publishes the caller's session against the same calendar version that authorized its journeys.</summary>
    public static async Task<Result> PublishAsync(
        ITrainingSessionRepository trainingSessionRepository,
        ITrainerCalendarRepository trainerCalendarRepository,
        ISchedulingUnitOfWork unitOfWork,
        TrainerId trainerId,
        Guid trainingSessionId,
        UserId account,
        ITrainingOffer trainingOffer,
        DateTimeOffset now,
        CancellationToken cancellationToken = default)
    {
        var publicationResult = await ConfirmTeachingAsync(
            trainingSessionRepository, trainerCalendarRepository, unitOfWork, trainerId, trainingSessionId,
            expectedVersion: null, account, async session => MemberCommitments.Check(
                session.Occurrences.Where(item => item.PostponedAt is null && item.ReplacementTrainerId is null)
                    .Select(item => item.Schedule),
                await trainingSessionRepository.GetCommitmentsAsync(account, trainerId, session.Id, cancellationToken)),
            (session, calendar) => TrainingSessionPlanningDomainService.PublishAsync(
                session, calendar, trainingOffer, now, cancellationToken), RoomReservation.Publication, cancellationToken);

        return publicationResult.Match(_ => Result.Success(), Result.Failure);
    }

    /// <summary>Check the new slot against the trainer's own attendance before moving the class.</summary>
    public static async Task<Result> RescheduleAsync(
        ITrainingSessionRepository sessions,
        ITrainerCalendarRepository calendars,
        ISchedulingUnitOfWork unitOfWork,
        TrainerId trainer,
        Guid sessionId,
        TrainingOccurrenceId occurrenceId,
        UserId account,
        RequestedReschedule reschedule,
        DateTimeOffset now,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(reschedule);
        var rescheduleResult = await ConfirmTeachingAsync(sessions, calendars, unitOfWork, trainer, sessionId,
            expectedVersion: null, account, async session => MemberCommitments.Check([reschedule.NewSchedule],
                await sessions.GetCommitmentsAsync(account, trainer, session.Id, cancellationToken)),
            (session, calendar) => Task.FromResult(reschedule.ApplyTo(session, calendar, occurrenceId, account, now)),
            RoomReservation.ForDate(reschedule.NewSchedule, occurrenceId), cancellationToken);

        return rescheduleResult.Match(_ => Result.Success(), Result.Failure);
    }

    // The calendar already refuses two taught classes at once under its own code, so only the classes
    // the trainer attends are read here. A draft may still overlap them until publication (USR-17).
    private static Task<Result<TrainingSession>> ProposeAsync(
        ITrainingSessionRepository trainingSessionRepository,
        ITrainerCalendarRepository trainerCalendarRepository,
        ISchedulingUnitOfWork unitOfWork,
        TrainerId trainerId,
        Guid trainingSessionId,
        byte[]? expectedVersion,
        Func<TrainingSession, TrainerCalendar, Result> change,
        RoomReservation? room,
        (UserId Account, Func<IReadOnlyList<OccurrenceSchedule>, Result> Check)? attendance,
        CancellationToken cancellationToken)
        => attendance is not { } attending
            ? ChangeWithTheCalendarAsync(trainingSessionRepository, trainerCalendarRepository, unitOfWork, trainerId,
                trainingSessionId, expectedVersion,
                (session, calendar) => Task.FromResult(change(session, calendar)), room, cancellationToken)
            : ConfirmTeachingAsync(trainingSessionRepository, trainerCalendarRepository, unitOfWork, trainerId,
                trainingSessionId, expectedVersion, attending.Account,
                async session => session.Status == TrainingSessionStatus.Published
                    ? attending.Check(await trainingSessionRepository.GetCommitmentsAsync(
                        attending.Account, trainer: null, session.Id, cancellationToken))
                    : Result.Success(),
                (session, calendar) => Task.FromResult(change(session, calendar)), room, cancellationToken);

    // Enrollments take the same lock on the account, so a seat and a class at the same hours are
    // decided one after the other, and the second reads the first.
    private static async Task<Result<TrainingSession>> ConfirmTeachingAsync(
        ITrainingSessionRepository trainingSessionRepository,
        ITrainerCalendarRepository trainerCalendarRepository,
        ISchedulingUnitOfWork unitOfWork,
        TrainerId trainerId,
        Guid trainingSessionId,
        byte[]? expectedVersion,
        UserId account,
        Func<TrainingSession, Task<Result>> checkCommitments,
        Func<TrainingSession, TrainerCalendar, Task<Result>> confirm,
        RoomReservation? room,
        CancellationToken cancellationToken)
    {
        await using var commitmentLock = await trainingSessionRepository.LockCommitmentsAsync(account, cancellationToken);
        var changeResult = await ChangeWithTheCalendarAsync(
            trainingSessionRepository,
            trainerCalendarRepository,
            unitOfWork,
            trainerId,
            trainingSessionId,
            expectedVersion,
            async (session, calendar) => await (await checkCommitments(session)).MatchAsync(
                async () => await confirm(session, calendar), Result.FailureAsync),
            room,
            cancellationToken);

        return await changeResult.MatchAsync(async session =>
        {
            await commitmentLock.CommitAsync(cancellationToken);
            return Result<TrainingSession>.Success(session);
        }, Result<TrainingSession>.FailureAsync);
    }

    private static async Task<Result<TrainingSession>> ChangeWithTheCalendarAsync(
        ITrainingSessionRepository trainingSessionRepository,
        ITrainerCalendarRepository trainerCalendarRepository,
        ISchedulingUnitOfWork unitOfWork,
        TrainerId trainerId,
        Guid trainingSessionId,
        byte[]? expectedVersion,
        Func<TrainingSession, TrainerCalendar, Task<Result>> decide,
        RoomReservation? room,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(trainingSessionRepository);
        ArgumentNullException.ThrowIfNull(trainerCalendarRepository);
        ArgumentNullException.ThrowIfNull(unitOfWork);
        ArgumentNullException.ThrowIfNull(decide);

        var trainingSession = await FindOwnAsync(trainingSessionRepository, trainerId, trainingSessionId, cancellationToken);
        if (trainingSession is null)
        {
            return Result<TrainingSession>.Failure(ErrorCodes.NotFound, NotFound(trainingSessionId));
        }

        if (expectedVersion is not null && !trainingSession.IsAtVersion(expectedVersion))
        {
            return Result<TrainingSession>.Failure(ErrorCodes.ConcurrencyConflict, SessionChanged);
        }

        var storedCalendar = await trainerCalendarRepository.GetByTrainerIdAsync(trainerId, cancellationToken);
        var trainerCalendar = storedCalendar ?? TrainerCalendar.OpenFor(trainerId);

        return room is null
            ? await ConfirmAsync()
            : await room.ConfirmAsync(trainingSessionRepository, trainingSession, ConfirmAsync, cancellationToken);

        async Task<Result<TrainingSession>> ConfirmAsync()
        {
            var decisionResult = await decide(trainingSession, trainerCalendar);
            return await decisionResult.MatchAsync(
                async () =>
                {
                    Stage(trainingSession, trainingSessionRepository);
                    Stage(storedCalendar, trainerCalendar, trainerCalendarRepository);

                    try
                    {
                        await unitOfWork.SaveChangesAsync(cancellationToken);
                    }
                    catch (Exception exception) when (exception is ConcurrencyConflictException or UniqueConstraintViolationException)
                    {
                        // Another request changed the session or the calendar first, or opened the
                        // trainer's first calendar a moment earlier: this decision was made on a state
                        // that is gone, and nothing of it was written.
                        return Result<TrainingSession>.Failure(ErrorCodes.ConcurrencyConflict, SessionChanged);
                    }

                    return Result<TrainingSession>.Success(trainingSession);
                },
                Result<TrainingSession>.FailureAsync);
        }
    }

    private static void Stage(TrainingSession trainingSession, ITrainingSessionRepository trainingSessionRepository)
    {
        if (trainingSession.Status == TrainingSessionStatus.Discarded)
        {
            trainingSessionRepository.Delete(trainingSession);
        }
        else
        {
            trainingSessionRepository.Update(trainingSession);
        }
    }

    // A calendar nobody stored yet is stored only if the decision committed the trainer to
    // something: freeing hours from a fresh calendar frees nothing, and leaves nothing to keep.
    private static void Stage(
        TrainerCalendar? storedCalendar,
        TrainerCalendar trainerCalendar,
        ITrainerCalendarRepository trainerCalendarRepository)
    {
        if (storedCalendar is not null)
        {
            trainerCalendarRepository.Update(storedCalendar);
        }
        else if (trainerCalendar.Commitments.Count > 0)
        {
            trainerCalendarRepository.Add(trainerCalendar);
        }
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

        var changeResult = await change(trainingSession);

        return await changeResult.MatchAsync(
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

    /// <summary>
    /// Creates a draft session for a training the caller owns, under the identifier the caller chose, and
    /// saves it.
    /// </summary>
    /// <remarks>
    /// The session's trainer is the trainer who owns the training. That fact belongs to the Training
    /// Catalog, so it is asked through <see cref="ITrainingOwnerQuery"/> (ADR 0116, ADR 0120). A
    /// training that does not exist and a training that is somebody else's answer the same thing,
    /// because to this caller they are the same thing: not a training a session can be created for.
    /// The draft starts from the price its training suggests, if any (ADR 0125).
    /// </remarks>
    /// <param name="trainingSessionRepository">Where the draft is staged.</param>
    /// <param name="trainingOwnerQuery">The Catalog's answer to which trainer owns a training.</param>
    /// <param name="trainingIndicativePriceQuery">The Catalog's answer to what a training usually costs.</param>
    /// <param name="unitOfWork">The Scheduling context's own unit of work (ADR 0114).</param>
    /// <param name="trainerId">The caller, who must own the training.</param>
    /// <param name="trainingSessionId">The identifier the draft takes.</param>
    /// <param name="trainingId">The training the session will deliver.</param>
    /// <param name="cancellationToken">A token to cancel the change.</param>
    /// <returns>Success, or <see cref="ErrorCodes.NotFound"/> when the caller owns no such training.</returns>
    public static async Task<Result> StartDraftAsync(
        ITrainingSessionRepository trainingSessionRepository,
        ITrainingOwnerQuery trainingOwnerQuery,
        ITrainingIndicativePriceQuery trainingIndicativePriceQuery,
        ISchedulingUnitOfWork unitOfWork,
        TrainerId trainerId,
        Guid trainingSessionId,
        Guid trainingId,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(trainingSessionRepository);
        ArgumentNullException.ThrowIfNull(trainingOwnerQuery);
        ArgumentNullException.ThrowIfNull(unitOfWork);
        ArgumentNullException.ThrowIfNull(trainerId);

        var ownerId = await trainingOwnerQuery.GetOwnerIdAsync(trainingId, cancellationToken);

        // No owner at all and another owner are the same refusal: no answer tells them apart.
        if (ownerId != trainerId.Value)
        {
            return Result.Failure(ErrorCodes.NotFound, $"Training with id `{trainingId}` not found.");
        }

        var trainingSession = TrainingSession.CreateDraft(
            TrainingSessionId.Create(trainingSessionId),
            TrainingId.Create(trainingId),
            trainerId,
            await StartingPriceFactory.FromTheTrainingAsync(trainingIndicativePriceQuery, trainingId, cancellationToken));

        trainingSessionRepository.Add(trainingSession);
        await unitOfWork.SaveChangesAsync(cancellationToken);

        return Result.Success();
    }

    /// <summary>
    /// Finds the caller's session, and only theirs: the one place a use case of either stack loads a
    /// session by its identifier (ADR 0122).
    /// </summary>
    /// <remarks>
    /// A session that is somebody else's is not found rather than refused: a refusal would confirm
    /// that the identifier names something real, and a session is read by nobody but its trainer.
    /// </remarks>
    /// <param name="trainingSessionRepository">Where the session is loaded.</param>
    /// <param name="trainerId">The caller, who must be the session's trainer.</param>
    /// <param name="trainingSessionId">The session asked for.</param>
    /// <param name="cancellationToken">A token to cancel the lookup.</param>
    /// <returns>The session, or <see langword="null"/> when the caller has no such session.</returns>
    public static async Task<TrainingSession?> FindOwnAsync(
        ITrainingSessionRepository trainingSessionRepository,
        TrainerId trainerId,
        Guid trainingSessionId,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(trainingSessionRepository);

        var trainingSession = await trainingSessionRepository.GetByIdAsync(
            TrainingSessionId.Create(trainingSessionId), cancellationToken);

        return trainingSession is not null && trainingSession.TrainerId == trainerId ? trainingSession : null;
    }

    /// <summary>
    /// Resolve a session for a disciplinary decision only. A replacement's confirmed
    /// assignment never confers general ownership or permission to edit the session.
    /// </summary>
    /// <param name="sessions">Where the session is loaded.</param>
    /// <param name="trainer">The signed-in trainer, when acting as a trainer.</param>
    /// <param name="forCenter">Whether the authenticated caller acts for the center.</param>
    /// <param name="trainingSessionId">The session under review.</param>
    /// <param name="now">The instant used for both the lookup and decision.</param>
    /// <param name="cancellationToken">A token to cancel the lookup.</param>
    /// <returns>The session if this caller may review it.</returns>
    public static async Task<TrainingSession?> FindForDisciplineAsync(
        ITrainingSessionRepository sessions, TrainerId? trainer, bool forCenter,
        Guid trainingSessionId, DateTimeOffset now, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(sessions);
        if (!forCenter && trainer is null)
        {
            return null;
        }

        var session = await sessions.GetByIdAsync(TrainingSessionId.Create(trainingSessionId), cancellationToken);
        return session is not null && (forCenter || DisciplineAuthority.CanAct(session, trainer!, now))
            ? session
            : null;
    }

    /// <summary>Limit access to the occurrence taught by this trainer, including earlier assignments.</summary>
    public static async Task<TrainingSession?> FindTeachingAsync(
        ITrainingSessionRepository trainingSessionRepository, TrainerId trainerId,
        Guid trainingSessionId, Guid? occurrenceId, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(trainingSessionRepository);
        var session = await trainingSessionRepository.GetByIdAsync(TrainingSessionId.Create(trainingSessionId), cancellationToken);
        return session is not null && ((occurrenceId is null && session.TrainerId == trainerId)
            || session.Occurrences.Any(item => (occurrenceId is null || item.Id.Value == occurrenceId)
                && (item.ReplacementTrainerId ?? session.TrainerId) == trainerId)) ? session : null;
    }

    /// <summary>
    /// Finds a session whose accommodation requests the caller may read, or <see langword="null"/>.
    /// </summary>
    /// <param name="sessions">Where sessions are found.</param>
    /// <param name="trainer">The calling trainer, or <see langword="null"/> for the administration.</param>
    /// <param name="trainingSessionId">The session asked for.</param>
    /// <param name="cancellationToken">A token to cancel the read.</param>
    /// <returns>The session, or <see langword="null"/> for anybody who organizes and teaches none of it.</returns>
    public static async Task<TrainingSession?> FindForAccommodationsAsync(
        ITrainingSessionRepository sessions, TrainerId? trainer, Guid trainingSessionId, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(sessions);
        var session = await sessions.GetByIdAsync(TrainingSessionId.Create(trainingSessionId), cancellationToken);
        return AccommodationProjections.MayRead(session, trainer) ? session : null;
    }

    private static ErrorSentence NotFound(Guid trainingSessionId) => $"Training session with id `{trainingSessionId}` not found.";
}
