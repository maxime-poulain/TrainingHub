using TrainingHub.Shared.Common.Results;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.EnrollmentAggregate.ValueObjects;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.TrainingSessionAggregate;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.TrainingSessionAggregate.ValueObjects;

namespace TrainingHub.Shared.Scheduling.Domain.Aggregates.EnrollmentAggregate;

/// <summary>
/// Enrolls a member in a session, changes the seat they hold on one occurrence and gives it back
/// on withdrawal or refusal, keeping the session and enrollment in step.
/// </summary>
/// <remarks>
/// <para>
/// The session owns its capacity and the count of its seats; an enrollment owns who holds one. The
/// invariant between them — a seat returned before teaching starts must be released — belongs to
/// neither, so it is kept here, the way <see cref="TrainingSessionPlanningDomainService"/> keeps a
/// session and its trainer's calendar in step (ADR 0117, ADR 0127). Both aggregates are saved by
/// the use case in one commit; the session's version settles two members racing for the last seat.
/// </para>
/// <para>
/// Static and stateless: the aggregates, the ports that answer a fact, and the present instant
/// arrive as parameters. An enrollment is started and ended through here alone, and a rule holds
/// that nothing else in the product takes or gives back a session's seat.
/// </para>
/// </remarks>
public static class EnrollmentDomainService
{
    /// <summary>
    /// Enrolls a member in a session: takes a seat of the kind asked for and starts the enrollment,
    /// at the session's present price and under the title its training carries now.
    /// </summary>
    /// <param name="trainingSession">The session, published.</param>
    /// <param name="enrollmentId">The identifier of the new enrollment.</param>
    /// <param name="participant">The member enrolling.</param>
    /// <param name="participantAsTrainer">
    /// The trainer the member also is, or <see langword="null"/> when they are nobody's trainer.
    /// </param>
    /// <param name="seat">The kind of seat asked for.</param>
    /// <param name="verification">Whether the member proved their address.</param>
    /// <param name="enrollments">Whether the member holds a seat or was refused in this session.</param>
    /// <param name="now">The present instant.</param>
    /// <param name="cancellationToken">A token to cancel the reads.</param>
    /// <param name="reviewedOffer">Terms the invited member saw before accepting.</param>
    /// <param name="offerId">The private invitation, which determines the seat on acceptance.</param>
    /// <param name="transferFrom">The session and enrollment the participant agrees to replace.</param>
    /// <param name="commitments">The member's other confirmed attendance and assigned teaching.</param>
    /// <param name="appointments">The effective seat or teaching venue on each other date.</param>
    /// <param name="travelAcknowledgment">The exact travel warning the member accepted, if any.</param>
    /// <param name="agreedTitle">
    /// What the Catalog calls the session's training now, for the enrollment to keep (ADR 0185), or
    /// <see langword="null"/> when it states none: a fact handed in, which refuses nothing.
    /// </param>
    /// <returns>
    /// The enrollment, or a refusal: the member is the session's trainer, has not proved their
    /// address, already holds a seat, was refused by the trainer, or the session refuses the seat — not published, kept for
    /// the participants it has, enrollment not open, no such seat, or none left.
    /// </returns>
    public static async Task<Result<Enrollment>> EnrollAsync(
        TrainingSession trainingSession,
        EnrollmentId enrollmentId,
        UserId participant,
        TrainerId? participantAsTrainer,
        DeliveryChoice seat,
        IParticipantVerification verification,
        IEnrollmentRepository enrollments,
        DateTimeOffset now,
        CancellationToken cancellationToken = default,
        WaitingEntryId? offerId = null,
        AgreedTitle? agreedTitle = null,
        LateOfferRevision? reviewedOffer = null,
        IReadOnlyList<OccurrenceSchedule>? commitments = null,
        (TrainingSession Session, Enrollment Enrollment)? transferFrom = null,
        IReadOnlyList<MemberAppointment>? appointments = null,
        TravelAcknowledgment? travelAcknowledgment = null)
    {
        ArgumentNullException.ThrowIfNull(trainingSession);
        ArgumentNullException.ThrowIfNull(enrollmentId);
        ArgumentNullException.ThrowIfNull(participant);
        ArgumentNullException.ThrowIfNull(seat);
        ArgumentNullException.ThrowIfNull(verification);
        ArgumentNullException.ThrowIfNull(enrollments);

        if (offerId is not null)
        {
            seat = trainingSession.LateApprovals.SingleOrDefault(approval => approval.OfferId == offerId)?.Seat
                ?? DeliveryChoice.Onsite;
        }

        var eligibilityResult = await CheckEligibilityAsync(
            trainingSession, participant, participantAsTrainer, verification, enrollments, cancellationToken);

        if (offerId is null && seat == DeliveryChoice.Onsite && trainingSession.EnrollmentPeriod?.HasClosedAt(now) == false &&
            trainingSession.WaitingEntries.Any(entry => entry.Member == participant && entry.ExpiresAt > now))
        {
            return Result<Enrollment>.Failure(TrainingSessionErrorCodes.SeatsExhausted, "Accept the reserved seat instead.");
        }

        Result CheckAvailability()
        {
            var days = trainingSession.Occurrences.Where(day => day.PostponedAt is null).Select(day => day.Schedule).ToArray();
            return MemberCommitments.Check(days, commitments ?? [])
                .Bind(() => MemberCommitments.CheckAttendance(days,
                    seat == DeliveryChoice.Onsite ? trainingSession.Delivery?.Location : null,
                    appointments ?? [], travelAcknowledgment, sessionVersion: trainingSession.RowVersion));
        }

        var admissionResult = transferFrom is { } source
            ? CheckTransfer(source.Session, source.Enrollment, trainingSession, participant, now).Bind(() => eligibilityResult)
            : eligibilityResult;

        var seatResult = admissionResult.Bind(() => offerId is null
            ? CheckAvailability().Bind(() => trainingSession.ReserveSeat(seat, now))
            : trainingSession.TakeOfferedSeat(participant, offerId, enrollmentId, now, CheckAvailability, reviewedOffer));

        return seatResult
            .Bind(() => offerId is null && trainingSession.WaitingEntries.Count > 0
                ? trainingSession.ReleaseWaitingEntry(participant, now)
                : Result.Success())
            .Match(
                () => Result<Enrollment>.Success(Enrollment.Start(
                    enrollmentId, trainingSession.Id, participant, seat,
                    trainingSession.Price ?? throw new InvalidOperationException("A published session has no price."),
                    agreedTitle,
                    now)),
                Result<Enrollment>.Failure)
            .Bind(replacement => transferFrom is { } original
                ? Withdraw(original.Session, original.Enrollment, now)
                    .Bind(() => original.Enrollment.LinkTransferTo(replacement))
                    .Match(() => Result<Enrollment>.Success(replacement), Result<Enrollment>.Failure)
                : Result<Enrollment>.Success(replacement));
    }

    // Preflight every condition of the withdrawal before reserving anything in the other session.
    private static Result CheckTransfer(
        TrainingSession source, Enrollment original, TrainingSession destination, UserId participant, DateTimeOffset now)
    {
        if (original.Status != EnrollmentStatus.Confirmed)
        {
            return Enrollment.NotActive();
        }

        if (source.Id != original.TrainingSessionId || original.Participant != participant
            || source.Id == destination.Id || source.TrainingId != destination.TrainingId
            || source.Price != original.AgreedPrice || destination.Price != original.AgreedPrice
            || source.HasBegun(now) || destination.HasBegun(now))
        {
            return Result.Failure(EnrollmentErrorCodes.InvalidTransfer,
                "Choose another session of the same training at the agreed price before either session begins.");
        }

        return source.CheckOpenEnrollment(now)
            .Bind(() => source.CheckSeatHeld(original.Seat, original.SeatOn));
    }

    /// <summary>Checks a member before admitting them to the session's waiting list.</summary>
    public static async Task<Result> JoinWaitingListAsync(
        TrainingSession trainingSession, UserId participant, TrainerId? participantAsTrainer,
        IParticipantVerification verification, IEnrollmentRepository enrollments,
        DateTimeOffset now, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(trainingSession);
        ArgumentNullException.ThrowIfNull(participant);
        ArgumentNullException.ThrowIfNull(verification);
        ArgumentNullException.ThrowIfNull(enrollments);

        var eligibilityResult = await CheckEligibilityAsync(
            trainingSession, participant, participantAsTrainer, verification, enrollments, cancellationToken);
        return eligibilityResult.Bind(() => trainingSession.JoinWaitingList(participant, now));
    }

    /// <summary>The same admission rules apply to joining, offering and enrolling.</summary>
    public static async Task<Result> CheckEligibilityAsync(
        TrainingSession trainingSession, UserId participant, TrainerId? participantAsTrainer,
        IParticipantVerification verification, IEnrollmentRepository enrollments,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(trainingSession);
        ArgumentNullException.ThrowIfNull(verification);
        ArgumentNullException.ThrowIfNull(enrollments);

        if (participantAsTrainer is not null && (participantAsTrainer == trainingSession.TrainerId
            || trainingSession.Occurrences.Any(item => item.ReplacementTrainerId == participantAsTrainer)))
        {
            return Result.Failure(EnrollmentErrorCodes.OwnSession,
                "A trainer does not enroll in their own session.");
        }

        if (!await verification.IsVerifiedAsync(participant, cancellationToken))
        {
            return Result.Failure(EnrollmentErrorCodes.UnverifiedParticipant,
                "Prove your email address before enrolling: every notice about the session is sent to it.");
        }

        if (await enrollments.HoldsASeatAsync(trainingSession.Id, participant, cancellationToken))
        {
            return Result.Failure(EnrollmentErrorCodes.AlreadyEnrolled,
                "You already hold a seat in this session.");
        }

        if (await enrollments.WasRefusedAsync(trainingSession.Id, participant, cancellationToken))
        {
            return Result.Failure(EnrollmentErrorCodes.RefusedByTheTrainer,
                "The trainer refused your enrollment in this session.");
        }

        return Result.Success();
    }

    /// <summary>Record one formal reprimand without ending participation.</summary>
    public static Result RecordReprimand(TrainingSession session, Enrollment enrollment, UserId author,
        TrainerId? trainer, bool forCenter, ReprimandSeverity severity, DateTimeOffset now,
        DisciplinaryJustification justification)
    {
        ArgumentNullException.ThrowIfNull(severity);
        ArgumentNullException.ThrowIfNull(justification);
        return CanAct(session, enrollment, author, trainer, forCenter, now)
            .Bind(() => enrollment.RecordReprimand(severity, author, now, justification));
    }

    /// <summary>End participation at the decision instant. Historical seats and the session remain intact.</summary>
    public static Result Exclude(TrainingSession session, Enrollment enrollment, UserId author,
        TrainerId? trainer, bool forCenter, ExclusionMotive motive, DateTimeOffset now)
    {
        ArgumentNullException.ThrowIfNull(motive);
        return CanAct(session, enrollment, author, trainer, forCenter, now)
            .Bind(() => enrollment.Exclude(motive, author, now));
    }

    /// <summary>Only administration can set aside a reprimand, retaining the original and a reason.</summary>
    public static Result CorrectReprimand(TrainingSession session, Enrollment enrollment, UserId author,
        bool forCenter, int index, DisciplinaryJustification justification, DateTimeOffset now)
    {
        ArgumentNullException.ThrowIfNull(justification);
        return Authorize(session, enrollment, author, null, forCenter, now)
            .Bind(() => enrollment.CorrectReprimand(index, author, now, justification));
    }

    /// <summary>Correct an exclusion even after the session ends. The original seats were never released.</summary>
    public static Result Reinstate(TrainingSession session, Enrollment enrollment, UserId author,
        bool forCenter, DateTimeOffset now, DisciplinaryJustification justification)
    {
        ArgumentNullException.ThrowIfNull(justification);
        return Authorize(session, enrollment, author, null, forCenter, now)
            .Bind(() => enrollment.Reinstate(author, now, justification, session.Cancellation?.CanceledAt));
    }

    /// <summary>Record handover or a witnessed response even after the session ends.</summary>
    public static Result RecordExclusionDocument(TrainingSession session, Enrollment enrollment, UserId author,
        TrainerId? trainer, bool forCenter, HandoverStep step, DateTimeOffset now)
    {
        ArgumentNullException.ThrowIfNull(step);
        return Authorize(session, enrollment, author, trainer, forCenter, now)
            .Bind(() => enrollment.RecordExclusionDocument(step, author, now));
    }

    private static Result Authorize(TrainingSession session, Enrollment enrollment, UserId author,
        TrainerId? trainer, bool forCenter, DateTimeOffset now)
    {
        ArgumentNullException.ThrowIfNull(session);
        ArgumentNullException.ThrowIfNull(enrollment);
        ArgumentNullException.ThrowIfNull(author);

        if (session.Id != enrollment.TrainingSessionId || author == enrollment.Participant
            || (!forCenter && (trainer is null || !DisciplineAuthority.CanAct(session, trainer, now))))
        {
            return Result.Failure(EnrollmentErrorCodes.NotAuthorized, "You cannot make this decision for this enrollment.");
        }

        return Result.Success();
    }

    private static Result CanAct(TrainingSession session, Enrollment enrollment, UserId author,
        TrainerId? trainer, bool forCenter, DateTimeOffset now)
    {
        return Authorize(session, enrollment, author, trainer, forCenter, now)
            .Bind(session.EnsureNotFinal).Bind(() =>
        {
            if (session.Status != TrainingSessionStatus.Published || !session.HasBegun(now))
            {
                return Result.Failure(EnrollmentErrorCodes.SessionNotStarted, "The session has not started.");
            }

            return session.Occurrences.Any(day => day.Schedule.EndsAt > now)
                ? Result.Success()
                : Result.Failure(TrainingSessionErrorCodes.AlreadyOver, "The session has already ended.");
        });
    }

    /// <summary>
    /// The session's trainer refuses an enrollment before the first occurrence starts.
    /// The enrollment retains the motive and the participant cannot rejoin this session (ADR 0147).
    /// </summary>
    /// <param name="trainingSession">The session owned by the trainer making the decision.</param>
    /// <param name="enrollment">The enrollment to refuse.</param>
    /// <param name="motive">The trainer's confidential reason.</param>
    /// <param name="now">The present instant.</param>
    /// <returns>Success if the enrollment still holds a seat and the session has not begun or ended.</returns>
    public static Result Refuse(TrainingSession trainingSession, Enrollment enrollment, ConductMotive motive, DateTimeOffset now)
    {
        ArgumentNullException.ThrowIfNull(motive);

        return GiveTheSeatBack(trainingSession, enrollment, now,
            () => enrollment.Refuse(motive, trainingSession.TrainerId, trainingSession.TrainingId, now));
    }

    /// <summary>Ends a confirmed enrollment during teaching, keeping earlier attendance intact.</summary>
    public static Result Leave(TrainingSession session, Enrollment enrollment, DateTimeOffset now)
    {
        ArgumentNullException.ThrowIfNull(session);
        ArgumentNullException.ThrowIfNull(enrollment);

        if (enrollment.TrainingSessionId != session.Id)
        {
            throw new ArgumentException("The enrollment is for another session.", nameof(enrollment));
        }

        return session.EnsureNotFinal()
            .Bind(() => enrollment.Status.CheckDeparture(session.Status, session.HasBegun(now),
                session.Occurrences.Any(day => day.NeedsReplacement || day.Schedule.EndsAt > now)))
            .Bind(() => session.ReleaseRemainingSeats(enrollment.Seat, enrollment.SeatOn, now))
            .Bind(() => enrollment.Leave(now));
    }

    /// <summary>
    /// Withdraws a participant from a session they no longer wish to follow, giving the seat back
    /// and announcing it, so the trainer is told and the participant gets a confirmation (ADR 0136).
    /// </summary>
    /// <param name="trainingSession">The session the enrollment is for.</param>
    /// <param name="enrollment">The enrollment to withdraw.</param>
    /// <param name="now">The present instant.</param>
    /// <returns>
    /// Success, or a refusal: the session is canceled or completed, the enrollment no longer holds
    /// a seat, or the session's first occurrence has begun.
    /// </returns>
    /// <exception cref="ArgumentException">The enrollment is for another session: a defect of the caller.</exception>
    public static Result Withdraw(TrainingSession trainingSession, Enrollment enrollment, DateTimeOffset now)
        => GiveTheSeatBack(trainingSession, enrollment, now, () => enrollment.Withdraw(now, byItsParticipant: true));

    /// <summary>
    /// Withdraws the enrollment of an account that was erased, giving the seat back without
    /// announcing a withdrawal the participant never chose (ADR 0127, ADR 0136).
    /// </summary>
    /// <param name="trainingSession">The session the enrollment is for.</param>
    /// <param name="enrollment">The enrollment to withdraw.</param>
    /// <param name="now">The present instant.</param>
    /// <returns>
    /// Success, or a refusal: the session is canceled or completed, the enrollment no longer holds
    /// a seat, or the session's first occurrence has begun.
    /// </returns>
    /// <exception cref="ArgumentException">The enrollment is for another session: a defect of the caller.</exception>
    public static Result WithdrawTheErasedAccount(TrainingSession trainingSession, Enrollment enrollment, DateTimeOffset now)
        => GiveTheSeatBack(trainingSession, enrollment, now, () => enrollment.Withdraw(now, byItsParticipant: false));

    private static Result GiveTheSeatBack(
        TrainingSession trainingSession,
        Enrollment enrollment,
        DateTimeOffset now,
        Func<Result> endEnrollment)
    {
        ArgumentNullException.ThrowIfNull(trainingSession);
        ArgumentNullException.ThrowIfNull(enrollment);

        if (enrollment.TrainingSessionId != trainingSession.Id)
        {
            throw new ArgumentException("The enrollment is for another session.", nameof(enrollment));
        }

        // A session canceled or completed answers first: what became of the seat with it is no
        // longer open to withdrawal or refusal (ADR 0145).
        return trainingSession.EnsureNotFinal().Bind(GiveItBack);

        Result GiveItBack()
        {
            if (enrollment.Status != EnrollmentStatus.Confirmed)
            {
                return Enrollment.NotActive();
            }

            if (trainingSession.HasBegun(now))
            {
                return Result.Failure(EnrollmentErrorCodes.SessionStarted,
                    "The session has begun. An enrollment can no longer be withdrawn or refused.");
            }

            TrainingOccurrenceId[] occurrencesInTheOtherSeat =
            [
                .. trainingSession.Occurrences
                    .Select(occurrence => occurrence.Id)
                    .Where(occurrenceId => enrollment.SeatOn(occurrenceId) != enrollment.Seat)
            ];

            return trainingSession.ReleaseSeat(enrollment.Seat, occurrencesInTheOtherSeat, now)
                .Bind(endEnrollment);
        }
    }

    /// <summary>
    /// Changes the seat a participant holds on one occurrence, from the room to the remote room or
    /// back, moving the seat on the session's occurrence and recording the change on the enrollment
    /// as one (ADR 0142).
    /// </summary>
    /// <remarks>
    /// Not a new enrollment: the session's count of participants and the other occurrences are left
    /// as they are. A recorded change is announced, so the trainer is told and the participant gets
    /// a confirmation (ADR 0143). Asking for the seat already held succeeds, changes nothing and
    /// announces nothing.
    /// </remarks>
    /// <param name="trainingSession">The session the enrollment is for.</param>
    /// <param name="enrollment">The enrollment whose seat changes.</param>
    /// <param name="trainingOccurrenceId">The occurrence the change is for.</param>
    /// <param name="seat">The kind of seat asked for.</param>
    /// <param name="now">The present instant.</param>
    /// <param name="appointments">The effective seat or teaching venue on each other date.</param>
    /// <param name="travelAcknowledgment">The exact travel warning the member accepted, if any.</param>
    /// <returns>
    /// Success, or a refusal: the session is canceled or completed, the enrollment no longer holds
    /// a seat, the session is not published, it has no such occurrence, it does not offer that kind of seat, the occurrence has begun or
    /// begins too soon, or every seat in the room is taken for that occurrence.
    /// </returns>
    /// <exception cref="ArgumentException">The enrollment is for another session: a defect of the caller.</exception>
    public static Result ChangeSeat(
        TrainingSession trainingSession,
        Enrollment enrollment,
        TrainingOccurrenceId trainingOccurrenceId,
        DeliveryChoice seat,
        DateTimeOffset now,
        IReadOnlyList<MemberAppointment>? appointments = null,
        TravelAcknowledgment? travelAcknowledgment = null)
    {
        ArgumentNullException.ThrowIfNull(trainingSession);
        ArgumentNullException.ThrowIfNull(enrollment);
        ArgumentNullException.ThrowIfNull(trainingOccurrenceId);
        ArgumentNullException.ThrowIfNull(seat);

        if (enrollment.TrainingSessionId != trainingSession.Id)
        {
            throw new ArgumentException("The enrollment is for another session.", nameof(enrollment));
        }

        // As for a withdrawal, a session canceled or completed answers first (ADR 0145).
        return trainingSession.EnsureNotFinal()
            .Bind(() => enrollment.Status != EnrollmentStatus.Confirmed
                ? Enrollment.NotActive()
                : trainingSession.MoveSeat(trainingOccurrenceId, enrollment.SeatOn(trainingOccurrenceId), seat, now,
                    schedule => MemberCommitments.CheckAttendance([schedule], trainingSession.Delivery?.Location,
                        appointments ?? [], travelAcknowledgment,
                        trainingSession.Occurrences.Where(day => day.Id != trainingOccurrenceId && day.PostponedAt is null)
                            .Select(day => day.Schedule), trainingSession.RowVersion)))
            .Bind(() => enrollment.ChangeSeat(trainingOccurrenceId, seat, now));
    }

    /// <summary>
    /// Ends an enrollment with the session it is for, once the session is canceled.
    /// </summary>
    /// <remarks>
    /// The seat is not given back: the session counts it still, as a record of who held a seat when
    /// it was called off, and a canceled session takes nobody new anyway (ADR 0135). The instant is
    /// the session's own, so every enrollment it ended agrees with it and with a later backfill.
    /// </remarks>
    /// <param name="trainingSession">The session the enrollment is for, already canceled.</param>
    /// <param name="enrollment">The enrollment to end.</param>
    /// <returns>
    /// Success, or a refusal: the session is not canceled, or the enrollment no longer holds a seat.
    /// </returns>
    /// <exception cref="ArgumentException">The enrollment is for another session: a defect of the caller.</exception>
    public static Result CancelWithItsSession(TrainingSession trainingSession, Enrollment enrollment)
    {
        ArgumentNullException.ThrowIfNull(trainingSession);
        ArgumentNullException.ThrowIfNull(enrollment);

        if (enrollment.TrainingSessionId != trainingSession.Id)
        {
            throw new ArgumentException("The enrollment is for another session.", nameof(enrollment));
        }

        if (trainingSession.Cancellation is not { } cancellation)
        {
            return Result.Failure(EnrollmentErrorCodes.SessionNotCanceled,
                "The session is not canceled: its enrollments do not end with it.");
        }

        return enrollment.CancelWithItsSession(cancellation.CanceledAt);
    }

    /// <summary>How far ahead of the first class a participant may reply.</summary>
    public static readonly TimeSpan ReconfirmationLeadTime = TimeSpan.FromDays(7);

    /// <summary>Records a reply to the schedule the participant saw, without changing their seat.</summary>
    public static Result Reconfirm(TrainingSession session, Enrollment enrollment, FirstScheduleId scheduleId, DateTimeOffset now)
    {
        ArgumentNullException.ThrowIfNull(session);
        ArgumentNullException.ThrowIfNull(enrollment);
        ArgumentNullException.ThrowIfNull(scheduleId);

        return enrollment.TrainingSessionId == session.Id && session.FirstScheduleId == scheduleId
            && enrollment.Status == EnrollmentStatus.Confirmed && session.Status == TrainingSessionStatus.Published
            && !session.HasBegun(now) && session.FirstScheduledStart is { } start
            && start > now && start <= now + ReconfirmationLeadTime
            ? enrollment.Reconfirm(scheduleId)
            : Enrollment.ReconfirmationUnavailable();
    }
}
