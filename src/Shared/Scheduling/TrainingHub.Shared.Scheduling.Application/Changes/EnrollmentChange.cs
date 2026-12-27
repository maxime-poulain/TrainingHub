using TrainingHub.Shared.Application.Accounts;
using TrainingHub.Shared.Application.Queries;
using TrainingHub.Shared.Common;
using TrainingHub.Shared.Common.Errors;
using TrainingHub.Shared.Common.Results;
using TrainingHub.Shared.Scheduling.Application.Factories;
using TrainingHub.Shared.Scheduling.Application.Projections;
using TrainingHub.Shared.Scheduling.Domain;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.EnrollmentAggregate;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.EnrollmentAggregate.ValueObjects;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.MakeUpAggregate;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.TrainingSessionAggregate;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.TrainingSessionAggregate.ValueObjects;

namespace TrainingHub.Shared.Scheduling.Application.Changes;

/// <summary>
/// A member enrolling in a session, changing the seat they hold for one occurrence, or withdrawing from
/// it, once for both stacks.
/// </summary>
/// <remarks>
/// <para>
/// The session is found by the question that answers a published session alone, and a member's
/// enrollment by its participant: an enrollment of somebody else's answers exactly what one that
/// does not exist does (ADR 0122, ADR 0127). The decision is
/// <see cref="EnrollmentDomainService"/>'s; this saves the session and the enrollment in one
/// commit, and answers the two ways that commit can lose a race.
/// </para>
/// <para>
/// A race on the last seat is the session's version: the other request took it first, and the
/// answer is a conflict to read again. A race on the member's own seat is the unique index over the
/// confirmed enrollments: the member enrolled from another tab, and the answer is the one the check
/// gives. A change of seat races for the last seat of the room the same way, on the session's
/// version (ADR 0142).
/// </para>
/// </remarks>
public static class EnrollmentChange
{
    private const string SessionChanged =
        "The session changed while you were enrolling: another member may have taken the last seat. Try again.";

    private const string WaitingListChanged =
        "The waiting list changed while your choice was being saved. Read it again, then try again.";

    private const string AccommodationsChanged =
        "The session or the enrollment changed while your request was being saved. Read it again, then try again.";

    /// <summary>
    /// Enrolls the caller in a published session.
    /// </summary>
    /// <param name="trainingSessionRepository">Where sessions are found and staged.</param>
    /// <param name="enrollmentRepository">Where enrollments are found and staged.</param>
    /// <param name="makeUpRepository">Where the make-up classes this session holds for the caller are found and staged.</param>
    /// <param name="participantVerification">Whether the caller proved their address.</param>
    /// <param name="trainingTitles">
    /// What the Catalog calls the session's training, asked once for the enrollment to keep (ADR 0185).
    /// </param>
    /// <param name="trainingPrerequisites">What the Catalog asks a participant to confirm (ADR 0203).</param>
    /// <param name="unitOfWork">Scheduling's unit of work.</param>
    /// <param name="enrollmentId">The identifier of the new enrollment.</param>
    /// <param name="trainingSessionId">The session asked for.</param>
    /// <param name="seat">The name of the seat asked for.</param>
    /// <param name="participant">The caller's account.</param>
    /// <param name="participantAsTrainer">The trainer the caller also is, or <see langword="null"/>.</param>
    /// <param name="now">The present instant, read once by the use case.</param>
    /// <param name="travelAcknowledgment">The reference of the exact travel warning accepted, if any.</param>
    /// <param name="offerId">The caller’s private reservation, for acceptance only.</param>
    /// <param name="transferFromEnrollmentId">The caller's enrollment to replace, for transfers only.</param>
    /// <param name="reviewedOffer">The terms reviewed for a transfer or late invitation.</param>
    /// <param name="prerequisitesReference">The reference of the prerequisites the caller confirmed, if any.</param>
    /// <param name="refundExpected">Whether the caller was told that a transfer keeps the refund of a later withdrawal (FIN-28).</param>
    /// <param name="cancellationToken">A token to cancel the use case.</param>
    /// <returns>The enrollment, or why it was refused.</returns>
    public static async Task<Result<Enrollment>> EnrollAsync(
        ITrainingSessionRepository trainingSessionRepository,
        IEnrollmentRepository enrollmentRepository,
        IMakeUpRepository makeUpRepository,
        IParticipantVerification participantVerification,
        ITrainingTitleQuery trainingTitles,
        ITrainingPrerequisitesQuery trainingPrerequisites,
        ISchedulingUnitOfWork unitOfWork,
        EnrollmentId enrollmentId,
        Guid trainingSessionId,
        string seat,
        UserId participant,
        TrainerId? participantAsTrainer,
        DateTimeOffset now,
        CancellationToken cancellationToken = default,
        WaitingEntryId? offerId = null,
        Guid? transferFromEnrollmentId = null,
        string? reviewedOffer = null,
        string? travelAcknowledgment = null,
        string? prerequisitesReference = null,
        bool refundExpected = false)
    {
        ArgumentNullException.ThrowIfNull(trainingSessionRepository);
        ArgumentNullException.ThrowIfNull(enrollmentRepository);
        ArgumentNullException.ThrowIfNull(makeUpRepository);
        ArgumentNullException.ThrowIfNull(trainingTitles);
        ArgumentNullException.ThrowIfNull(trainingPrerequisites);
        ArgumentNullException.ThrowIfNull(unitOfWork);

        await using var commitmentLock = await trainingSessionRepository.LockCommitmentsAsync(participant, cancellationToken);
        var choiceResult = DeliveryChoice.Create(seat);
        var trainingSession = await trainingSessionRepository.GetPublishedAsync(
            TrainingSessionId.Create(trainingSessionId), cancellationToken);

        if (trainingSession is null)
        {
            return Result<Enrollment>.Failure(ErrorCodes.NotFound, SessionNotFound(trainingSessionId));
        }

        (TrainingSession Session, Enrollment Enrollment)? transferFrom = null;
        if (reviewedOffer is not null && transferFromEnrollmentId is null && offerId is null)
        {
            return Result<Enrollment>.Failure(EnrollmentErrorCodes.InvalidTransfer, "Choose the enrollment to replace.");
        }

        if (transferFromEnrollmentId is { } originalId)
        {
            var original = await FindOwnAsync(enrollmentRepository, participant, originalId, cancellationToken);
            if (original is null)
            {
                return Result<Enrollment>.Failure(ErrorCodes.NotFound, EnrollmentNotFound(originalId));
            }

            var source = await trainingSessionRepository.GetEnrolledInAsync(original.TrainingSessionId, cancellationToken);
            if (source is null)
            {
                return Result<Enrollment>.Failure(ErrorCodes.NotFound, EnrollmentNotFound(originalId));
            }

            var offered = OfferedSessionProjections.ToOfferedDtoExpression(now).Compile()(trainingSession);
            if (!string.Equals(reviewedOffer, offered.OfferRevision, StringComparison.Ordinal))
            {
                return Result<Enrollment>.Failure(EnrollmentErrorCodes.OfferChanged,
                    "The offer has changed. Review the current dates, delivery and price before transferring.");
            }

            transferFrom = (source, original);
        }

        // Only the commitment being replaced disappears. Admission still rejects a seat already held.
        var appointments = await trainingSessionRepository.GetAppointmentsAsync(
            participant, participantAsTrainer, transferFrom?.Session.Id ?? trainingSession.Id, cancellationToken);
        var proposals = await makeUpRepository.GetProposedToAsync(participant, trainingSession.Id, cancellationToken);

        var enrollmentResult = await choiceResult.MatchAsync(
            async choice => await EnrollmentDomainService.EnrollAsync(
                trainingSession,
                enrollmentId,
                participant,
                participantAsTrainer,
                choice,
                participantVerification,
                enrollmentRepository,
                now,
                cancellationToken,
                offerId,
                reviewedOffer: LateOfferRevision.TryFrom(reviewedOffer, out var revision) ? revision : null,
                agreedTitle: await AgreedTitleFactory.FromTheTrainingAsync(
                    trainingTitles, trainingSession.TrainingId.Value, cancellationToken),
                transferFrom: transferFrom,
                appointments: appointments,
                travelAcknowledgment: TravelAcknowledgment.TryFrom(travelAcknowledgment, out var accepted) ? accepted : null,
                prerequisites: await StatedPrerequisitesFactory.FromTheTrainingAsync(
                    trainingPrerequisites, trainingSession.TrainingId.Value, cancellationToken),
                confirmedPrerequisites: PrerequisitesReference.TryFrom(prerequisitesReference, out var confirmed) ? confirmed : null,
                proposals: proposals,
                refundExpected: refundExpected),
            Result<Enrollment>.FailureAsync);

        return await enrollmentResult.MatchAsync(
            async enrollment =>
            {
                trainingSessionRepository.Update(trainingSession);
                enrollmentRepository.Add(enrollment);
                foreach (var proposal in proposals)
                {
                    makeUpRepository.Update(proposal);
                }

                if (transferFrom is { } previous)
                {
                    trainingSessionRepository.Update(previous.Session);
                    enrollmentRepository.Update(previous.Enrollment);
                }

                try
                {
                    await unitOfWork.SaveChangesAsync(cancellationToken);
                    await commitmentLock.CommitAsync(cancellationToken);
                }
                catch (UniqueConstraintViolationException)
                {
                    return Result<Enrollment>.Failure(EnrollmentErrorCodes.AlreadyEnrolled,
                        "You already hold a seat in this session.");
                }
                catch (ConcurrencyConflictException)
                {
                    return Result<Enrollment>.Failure(ErrorCodes.ConcurrencyConflict, SessionChanged);
                }

                return Result<Enrollment>.Success(enrollment);
            },
            Result<Enrollment>.FailureAsync);
    }

    /// <summary>Checks ownership before reading or changing the enrollment and commits both roots together.</summary>
    public static async Task<Result> RefuseAsync(
        ITrainingSessionRepository trainingSessionRepository,
        IEnrollmentRepository enrollmentRepository,
        ISchedulingUnitOfWork unitOfWork,
        TrainerId trainerId,
        Guid trainingSessionId,
        Guid enrollmentId,
        string motive,
        string? explanation,
        TimeProvider timeProvider,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(enrollmentRepository);
        ArgumentNullException.ThrowIfNull(timeProvider);

        var changeResult = await OwnTrainingSessionChange.ActAsync(
            trainingSessionRepository, unitOfWork, trainerId, trainingSessionId,
            async session =>
            {
                var enrollment = await enrollmentRepository.GetByIdAsync(EnrollmentId.Create(enrollmentId), cancellationToken);
                if (enrollment is null || enrollment.TrainingSessionId != session.Id)
                {
                    return Result.Failure(ErrorCodes.NotFound, EnrollmentNotFound(enrollmentId));
                }

                return ConductMotive.Create(motive, explanation).Match(
                    reason => EnrollmentDomainService.Refuse(session, enrollment, reason, timeProvider.GetUtcNow())
                        .Tap(() => enrollmentRepository.Update(enrollment)),
                    Result.Failure);
            },
            cancellationToken);

        return changeResult.Match(_ => Result.Success(), Result.Failure);
    }

    /// <summary>Ends ongoing participation, preserving the trainer's evidence for classes already started.</summary>
    public static Task<Result> LeaveAsync(
        ITrainingSessionRepository trainingSessionRepository,
        IEnrollmentRepository enrollmentRepository,
        ISchedulingUnitOfWork unitOfWork,
        Guid enrollmentId,
        UserId participant,
        DateTimeOffset now,
        CancellationToken cancellationToken = default)
        => ChangeOwnAsync(trainingSessionRepository, enrollmentRepository, unitOfWork, enrollmentId, participant,
            (session, enrollment) => Task.FromResult(EnrollmentDomainService.Leave(session, enrollment, now)),
            "The session or enrollment changed while you were leaving. Try again.", cancellationToken);

    /// <summary>
    /// Declines one occurrence moved since the caller enrolled, keeping the others (ADR 0196).
    /// </summary>
    /// <param name="trainingSessionRepository">Where sessions are found and staged.</param>
    /// <param name="enrollmentRepository">Where enrollments are found and staged.</param>
    /// <param name="unitOfWork">Scheduling's unit of work.</param>
    /// <param name="enrollmentId">The caller's enrollment, which goes on.</param>
    /// <param name="trainingOccurrenceId">The occurrence declined.</param>
    /// <param name="expectedStart">The start the caller was shown when they answered.</param>
    /// <param name="participant">The caller's account.</param>
    /// <param name="now">The present instant, read once by the use case.</param>
    /// <param name="cancellationToken">A token to cancel the use case.</param>
    /// <returns>Success, or why the answer was refused.</returns>
    public static Task<Result> DeclineOccurrenceAsync(
        ITrainingSessionRepository trainingSessionRepository,
        IEnrollmentRepository enrollmentRepository,
        ISchedulingUnitOfWork unitOfWork,
        Guid enrollmentId,
        Guid trainingOccurrenceId,
        DateTimeOffset expectedStart,
        UserId participant,
        DateTimeOffset now,
        CancellationToken cancellationToken = default)
        => ChangeOwnAsync(trainingSessionRepository, enrollmentRepository, unitOfWork, enrollmentId, participant,
            (session, enrollment) => Task.FromResult(EnrollmentDomainService.DeclineOccurrence(
                session, enrollment, TrainingOccurrenceId.Create(trainingOccurrenceId), expectedStart, now)),
            "The session or enrollment changed while you were answering. Review the latest date and try again.", cancellationToken);

    /// <summary>
    /// Shares the caller's practical needs for a session, in place of any they shared before.
    /// </summary>
    /// <remarks>
    /// The account is looked up after the enrollment is read. An access token outlives an erased
    /// account, and the erasure's own reaction rewrites the enrollment: whichever comes second
    /// finds the account gone or loses on the version, so no request survives the erasure (ADR 0202).
    /// </remarks>
    /// <param name="trainingSessionRepository">Where sessions are found and staged.</param>
    /// <param name="enrollmentRepository">Where enrollments are found and staged.</param>
    /// <param name="unitOfWork">Scheduling's unit of work.</param>
    /// <param name="accounts">Where the caller's account is looked up.</param>
    /// <param name="enrollmentId">The caller's enrollment.</param>
    /// <param name="needs">The names of the needs chosen.</param>
    /// <param name="consent">Whether the caller agreed to share them.</param>
    /// <param name="participant">The caller's account.</param>
    /// <param name="now">The present instant, read once by the use case.</param>
    /// <param name="cancellationToken">A token to cancel the use case.</param>
    /// <returns>Success, or why the request was refused.</returns>
    public static Task<Result> RequestAccommodationsAsync(
        ITrainingSessionRepository trainingSessionRepository,
        IEnrollmentRepository enrollmentRepository,
        ISchedulingUnitOfWork unitOfWork,
        IAccountSearch accounts,
        Guid enrollmentId,
        IReadOnlyCollection<string> needs,
        bool consent,
        UserId participant,
        DateTimeOffset now,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(accounts);

        return ChangeOwnAsync(trainingSessionRepository, enrollmentRepository, unitOfWork, enrollmentId, participant,
            async (session, enrollment) => await accounts.ExistsAsync(participant.Value, cancellationToken)
                ? AccommodationRequestFactory.Create(needs, consent, now)
                    .Match(request => enrollment.RequestAccommodations(session, request, now), Result.Failure)
                : Result.Failure(ErrorCodes.NotFound, EnrollmentNotFound(enrollmentId)),
            AccommodationsChanged, cancellationToken);
    }

    /// <summary>
    /// Deletes the practical needs the caller shared for a session.
    /// </summary>
    /// <param name="trainingSessionRepository">Where sessions are found and staged.</param>
    /// <param name="enrollmentRepository">Where enrollments are found and staged.</param>
    /// <param name="unitOfWork">Scheduling's unit of work.</param>
    /// <param name="enrollmentId">The caller's enrollment.</param>
    /// <param name="participant">The caller's account.</param>
    /// <param name="cancellationToken">A token to cancel the use case.</param>
    /// <returns>Success, also when nothing was shared, or why the deletion was not saved.</returns>
    public static Task<Result> DeleteAccommodationRequestAsync(
        ITrainingSessionRepository trainingSessionRepository,
        IEnrollmentRepository enrollmentRepository,
        ISchedulingUnitOfWork unitOfWork,
        Guid enrollmentId,
        UserId participant,
        CancellationToken cancellationToken = default)
        => ChangeOwnAsync(trainingSessionRepository, enrollmentRepository, unitOfWork, enrollmentId, participant,
            (_, enrollment) => Task.FromResult(enrollment.DeleteAccommodationRequest()),
            AccommodationsChanged, cancellationToken);

    /// <summary>
    /// Withdraws the caller from a session they enrolled in.
    /// </summary>
    /// <remarks>
    /// The reminder worker may record at the same moment that the caller was asked to confirm their
    /// attendance. The same withdrawal is then saved once more. Any other change answers the conflict,
    /// and no other use case has this exception (ENR-108, ADR 0209).
    /// </remarks>
    /// <param name="trainingSessionRepository">Where sessions are found and staged.</param>
    /// <param name="enrollmentRepository">Where enrollments are found and staged.</param>
    /// <param name="unitOfWork">Scheduling's unit of work.</param>
    /// <param name="enrollmentId">The enrollment to withdraw.</param>
    /// <param name="refundExpected">Whether the caller was told they would be refunded when they decided (FIN-29).</param>
    /// <param name="participant">The caller's account.</param>
    /// <param name="now">The present instant, read once by the use case.</param>
    /// <param name="cancellationToken">A token to cancel the use case.</param>
    /// <returns>Success, or why the withdrawal was refused.</returns>
    public static async Task<Result> WithdrawAsync(
        ITrainingSessionRepository trainingSessionRepository,
        IEnrollmentRepository enrollmentRepository,
        ISchedulingUnitOfWork unitOfWork,
        Guid enrollmentId,
        bool refundExpected,
        UserId participant,
        DateTimeOffset now,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(trainingSessionRepository);
        ArgumentNullException.ThrowIfNull(enrollmentRepository);
        ArgumentNullException.ThrowIfNull(unitOfWork);

        return await ChangeOwnAsync(
            trainingSessionRepository,
            enrollmentRepository,
            unitOfWork,
            enrollmentId,
            participant,
            (trainingSession, enrollment) => Task.FromResult(EnrollmentDomainService.Withdraw(trainingSession, enrollment, now, refundExpected)),
            "The session or the enrollment changed while you were withdrawing. Try again.",
            cancellationToken,
            acceptsWhatWon: enrollment => enrollmentRepository.AcceptConcurrentInvitationAsync(enrollment, cancellationToken));
    }

    /// <summary>
    /// Changes the seat the caller holds for one occurrence of a session they enrolled in.
    /// </summary>
    /// <param name="trainingSessionRepository">Where sessions are found and staged.</param>
    /// <param name="enrollmentRepository">Where enrollments are found and staged.</param>
    /// <param name="unitOfWork">Scheduling's unit of work.</param>
    /// <param name="enrollmentId">The enrollment whose seat changes.</param>
    /// <param name="trainingOccurrenceId">The occurrence the change is for.</param>
    /// <param name="seat">The name of the seat asked for.</param>
    /// <param name="participant">The caller's account.</param>
    /// <param name="now">The present instant, read once by the use case.</param>
    /// <param name="cancellationToken">A token to cancel the use case.</param>
    /// <param name="travelAcknowledgment">The reference of the exact travel warning accepted, if any.</param>
    /// <param name="participantAsTrainer">The member’s trainer identity, when applicable.</param>
    /// <returns>Success, or why the change was refused.</returns>
    public static async Task<Result> ChangeSeatAsync(
        ITrainingSessionRepository trainingSessionRepository,
        IEnrollmentRepository enrollmentRepository,
        ISchedulingUnitOfWork unitOfWork,
        Guid enrollmentId,
        Guid trainingOccurrenceId,
        string seat,
        UserId participant,
        DateTimeOffset now,
        CancellationToken cancellationToken = default,
        TrainerId? participantAsTrainer = null,
        string? travelAcknowledgment = null)
    {
        ArgumentNullException.ThrowIfNull(trainingSessionRepository);
        ArgumentNullException.ThrowIfNull(enrollmentRepository);
        ArgumentNullException.ThrowIfNull(unitOfWork);

        await using var commitmentLock = await trainingSessionRepository.LockCommitmentsAsync(participant, cancellationToken);
        var changeResult = await DeliveryChoice.Create(seat).MatchAsync(
            async choice => await ChangeOwnAsync(
                trainingSessionRepository,
                enrollmentRepository,
                unitOfWork,
                enrollmentId,
                participant,
                async (trainingSession, enrollment) => EnrollmentDomainService.ChangeSeat(
                    trainingSession, enrollment, TrainingOccurrenceId.Create(trainingOccurrenceId), choice, now,
                    choice == DeliveryChoice.Onsite
                        ? await trainingSessionRepository.GetAppointmentsAsync(
                            participant, participantAsTrainer, trainingSession.Id, cancellationToken)
                        : [],
                    TravelAcknowledgment.TryFrom(travelAcknowledgment, out var accepted) ? accepted : null),
                "The session changed while you were changing your seat: another participant may have taken the last seat in the room. Try again.",
                cancellationToken),
            Result.FailureAsync);

        return await changeResult.MatchAsync(
            async () =>
            {
                await commitmentLock.CommitAsync(cancellationToken);
                return Result.Success();
            },
            Result.FailureAsync);
    }

    // The caller's own enrollment and its session, changed by one decision of the domain and saved
    // in one commit. The session is found whatever became of it since, so that a canceled or a
    // completed one answers for itself (ADR 0145); only a session gone since answers not found.
    internal static async Task<Result> ChangeOwnAsync(
        ITrainingSessionRepository trainingSessionRepository,
        IEnrollmentRepository enrollmentRepository,
        ISchedulingUnitOfWork unitOfWork,
        Guid enrollmentId,
        UserId participant,
        Func<TrainingSession, Enrollment, Task<Result>> decide,
        ErrorSentence lostRace,
        CancellationToken cancellationToken,
        ErrorCode? lostRaceCode = null,
        Func<Enrollment, Task<bool>>? acceptsWhatWon = null)
    {
        ArgumentNullException.ThrowIfNull(trainingSessionRepository);
        ArgumentNullException.ThrowIfNull(unitOfWork);

        var enrollment = await FindOwnAsync(enrollmentRepository, participant, enrollmentId, cancellationToken);
        if (enrollment is null)
        {
            return Result.Failure(ErrorCodes.NotFound, EnrollmentNotFound(enrollmentId));
        }

        var trainingSession = await trainingSessionRepository.GetEnrolledInAsync(enrollment.TrainingSessionId, cancellationToken);
        if (trainingSession is null)
        {
            return Result.Failure(ErrorCodes.NotFound, $"The session of enrollment `{enrollmentId}` no longer exists.");
        }

        // A withdrawal changes the status and a seat change appends to the history. Let the domain
        // check even a repeated request before deciding whether either aggregate needs saving (ENR-29).
        var previousStatus = enrollment.Status;
        var previousReply = enrollment.ReconfirmedScheduleId;
        var previousChangeCount = enrollment.SeatChanges.Count;
        var previousDeclineCount = enrollment.DeclinedOccurrences.Count;
        ParticipationBreak[] previousBreaks = [.. enrollment.ParticipationBreaks];
        var previousRequest = enrollment.AccommodationRequest;

        var decisionResult = await decide(trainingSession, enrollment);
        return await decisionResult.MatchAsync(
            async () =>
            {
                if (enrollment.Status == previousStatus && enrollment.SeatChanges.Count == previousChangeCount
                    && enrollment.DeclinedOccurrences.Count == previousDeclineCount
                    && enrollment.ParticipationBreaks.SequenceEqual(previousBreaks)
                    && enrollment.ReconfirmedScheduleId == previousReply
                    && enrollment.AccommodationRequest == previousRequest)
                {
                    return Result.Success();
                }

                trainingSessionRepository.Update(trainingSession);
                enrollmentRepository.Update(enrollment);

                // Nothing is decided twice: the second save writes what the first one staged, the
                // decision and the facts its events announced, and a third never happens.
                return await SavesAsync(unitOfWork, cancellationToken)
                       || (acceptsWhatWon is not null && await acceptsWhatWon(enrollment)
                           && await SavesAsync(unitOfWork, cancellationToken))
                    ? Result.Success()
                    : Result.Failure(lostRaceCode ?? ErrorCodes.ConcurrencyConflict, lostRace);
            },
            Result.FailureAsync);
    }

    private static async Task<bool> SavesAsync(ISchedulingUnitOfWork unitOfWork, CancellationToken cancellationToken)
    {
        try
        {
            await unitOfWork.SaveChangesAsync(cancellationToken);
            return true;
        }
        catch (ConcurrencyConflictException)
        {
            return false;
        }
    }

    /// <summary>
    /// Finds the caller's own enrollment, or <see langword="null"/> when there is none — including
    /// when it is somebody else's.
    /// </summary>
    /// <param name="enrollmentRepository">Where enrollments are found.</param>
    /// <param name="participant">The caller's account.</param>
    /// <param name="enrollmentId">The enrollment asked for.</param>
    /// <param name="cancellationToken">A token to cancel the read.</param>
    /// <returns>The enrollment, or <see langword="null"/>.</returns>
    public static async Task<Enrollment?> FindOwnAsync(
        IEnrollmentRepository enrollmentRepository,
        UserId participant,
        Guid enrollmentId,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(enrollmentRepository);

        var enrollment = await enrollmentRepository.GetByIdAsync(EnrollmentId.Create(enrollmentId), cancellationToken);

        return enrollment is not null && enrollment.Participant == participant ? enrollment : null;
    }

    /// <summary>The sentence of an enrollment that is not the caller's, or not at all.</summary>
    /// <param name="enrollmentId">The enrollment asked for.</param>
    /// <returns>The sentence.</returns>
    public static ErrorSentence EnrollmentNotFound(Guid enrollmentId) => $"Enrollment with id `{enrollmentId}` not found.";

    /// <summary>What a session nobody can enroll in answers.</summary>
    public static ErrorSentence SessionNotFound(Guid trainingSessionId) =>
        $"No published training session with id `{trainingSessionId}`.";

    /// <summary>Joins the list or releases a particular request, under the session's version.</summary>
    public static async Task<Result> ChangeWaitingListAsync(
        ITrainingSessionRepository trainingSessionRepository,
        IEnrollmentRepository enrollmentRepository,
        IParticipantVerification participantVerification,
        ISchedulingUnitOfWork unitOfWork,
        WaitingListRequest request,
        DateTimeOffset now,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(trainingSessionRepository);
        ArgumentNullException.ThrowIfNull(request);
        ArgumentNullException.ThrowIfNull(unitOfWork);

        // Only a published session is joined, but a request outlives its session and can still be left (WAI-14).
        var sessionId = TrainingSessionId.Create(request.TrainingSessionId);
        var session = request.WaitingEntryId is null
            ? await trainingSessionRepository.GetPublishedAsync(sessionId, cancellationToken)
            : await trainingSessionRepository.GetWaitedForAsync(sessionId, request.Participant, cancellationToken);
        if (session is null)
        {
            return Result.Failure(ErrorCodes.NotFound, request.WaitingEntryId is null
                ? SessionNotFound(request.TrainingSessionId)
                : "Waiting entry not found.");
        }

        var changeResult = request.WaitingEntryId is { } id
            ? session.LeaveWaitingList(request.Participant, WaitingEntryId.Create(id), now)
            : await EnrollmentDomainService.EndRequestLeftBehind(session,
                    await trainingSessionRepository.GetOthersWaitedForAsync(sessionId, request.Participant, cancellationToken), request.Participant, now)
                .MatchAsync(
                    async () => await EnrollmentDomainService.JoinWaitingListAsync(session, request.Participant, request.ParticipantAsTrainer,
                        participantVerification, enrollmentRepository, now, cancellationToken),
                    Result.FailureAsync);

        return await changeResult.MatchAsync(
            async () =>
            {
                trainingSessionRepository.Update(session);
                try
                {
                    await unitOfWork.SaveChangesAsync(cancellationToken);
                }
                catch (Exception exception) when (exception is ConcurrencyConflictException or UniqueConstraintViolationException)
                {
                    return Result.Failure(ErrorCodes.ConcurrencyConflict, WaitingListChanged);
                }

                return Result.Success();
            },
            Result.FailureAsync);
    }

    /// <summary>Records the caller's reply and checks both versions on save.</summary>
    public static Task<Result> ReconfirmAsync(
        ITrainingSessionRepository trainingSessionRepository,
        IEnrollmentRepository enrollmentRepository,
        ISchedulingUnitOfWork unitOfWork,
        Guid enrollmentId,
        Guid firstScheduleId,
        UserId participant,
        DateTimeOffset now,
        CancellationToken cancellationToken) =>
        ChangeOwnAsync(trainingSessionRepository, enrollmentRepository, unitOfWork, enrollmentId, participant,
            (session, enrollment) => Task.FromResult(EnrollmentDomainService.Reconfirm(
                session, enrollment, FirstScheduleId.Create(firstScheduleId), now)),
            "The schedule or enrollment changed. Review your enrollment.", cancellationToken,
            // The answer has a code of its own: the participant reviews their enrollment instead of trying again.
            EnrollmentErrorCodes.ReconfirmationOutdated);
}
