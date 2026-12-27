using TrainingHub.Shared.Common.Results;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.EnrollmentAggregate.ValueObjects;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.MakeUpAggregate;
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
public static partial class EnrollmentDomainService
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
    /// <param name="refundExpected">Whether the participant was told that changing session keeps the refund of a later withdrawal.</param>
    /// <param name="commitments">The member's other confirmed attendance and assigned teaching.</param>
    /// <param name="appointments">The effective seat or teaching venue on each other date.</param>
    /// <param name="travelAcknowledgment">The exact travel warning the member accepted, if any.</param>
    /// <param name="agreedTitle">
    /// What the Catalog calls the session's training now, for the enrollment to keep (ADR 0185), or
    /// <see langword="null"/> when it states none: a fact handed in, which refuses nothing.
    /// </param>
    /// <param name="prerequisites">
    /// What the Catalog states now that a participant should know before the training (ADR 0203), or
    /// <see langword="null"/> when it states nothing, and nothing is asked.
    /// </param>
    /// <param name="confirmedPrerequisites">The text the member saw and confirmed, if any.</param>
    /// <param name="proposals">
    /// The make-up classes this session holds for the member until they answer. The seat takes their place, and
    /// each request goes back to its trainer for free (ENR-103). A refusal leaves them as they were.
    /// </param>
    /// <returns>
    /// The enrollment, or a refusal: the member is the session's trainer, has not proved their
    /// address, already holds a seat, was refused by the trainer, the session refuses the seat — not
    /// published, kept for the participants it has, enrollment not open, no such seat, or none left —
    /// the member has another class at that time, did not confirm the prerequisites the training
    /// states now, or has too short a trip they did not accept.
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
        TravelAcknowledgment? travelAcknowledgment = null,
        StatedPrerequisites? prerequisites = null,
        PrerequisitesReference? confirmedPrerequisites = null,
        IReadOnlyCollection<MakeUp>? proposals = null,
        bool refundExpected = false)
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

        PrerequisitesDeclaration? declaration = null;

        // Every seat is taken through here, by the member themselves, so each path asks (ADR 0203).
        // The session runs this check once its own rules have passed and before it changes: nobody
        // is asked to confirm a text for a seat they cannot have (ENR-41).
        Result CheckPrerequisites() => prerequisites is null
            ? Result.Success()
            : prerequisites.Confirm(confirmedPrerequisites, now).Match(
                declared =>
                {
                    declaration = declared;
                    return Result.Success();
                },
                Result.Failure);

        Result CheckAvailability()
        {
            var days = trainingSession.Occurrences.Where(day => day.PostponedAt is null)
                .Select(day => (day.Schedule, PlaceOf(trainingSession, day, seat))).ToArray();
            return MemberCommitments.Check(days.Select(day => day.Schedule),
                    [.. commitments ?? [], .. (appointments ?? []).Select(appointment => appointment.Schedule)])
                .Bind(CheckPrerequisites)
                .Bind(() => MemberCommitments.CheckAttendance(days,
                    appointments ?? [], travelAcknowledgment, sessionVersion: trainingSession.RowVersion));
        }

        var admissionResult = transferFrom is { } source
            ? CheckTransfer(source.Session, source.Enrollment, trainingSession, participant, now)
                .Bind(() => CheckRefundStillDue(source.Session, source.Enrollment, now, refundExpected))
                .Bind(() => eligibilityResult)
            : eligibilityResult;

        // The place in the room is theirs already, so their own request for a seat does not come before them (ENR-103).
        var holder = proposals?.Any(makeUp => makeUp.Seat == DeliveryChoice.Onsite) == true ? participant : null;
        var seatResult = admissionResult.Bind(() => TakeTheSeatOfTheirProposals(trainingSession, proposals ?? [], now, () => offerId is null
            ? trainingSession.ReserveSeat(seat, now, CheckAvailability, holder)
            : trainingSession.TakeOfferedSeat(participant, offerId, enrollmentId, now, CheckAvailability, reviewedOffer)));

        return seatResult
            .Bind(() => offerId is null && trainingSession.WaitingEntries.Count > 0
                ? trainingSession.ReleaseWaitingEntry(participant, now)
                : Result.Success())
            .Match(
                () => Result<Enrollment>.Success(Enrollment.Start(
                    enrollmentId, trainingSession.Id, participant, seat,
                    trainingSession.Price ?? throw new InvalidOperationException("A published session has no price."),
                    agreedTitle,
                    declaration,
                    now)),
                Result<Enrollment>.Failure)
            .Bind(replacement => transferFrom is { } original
                ? LeaveForAnotherSession(original.Session, original.Enrollment, replacement, now)
                    .Match(() => Result<Enrollment>.Success(replacement), Result<Enrollment>.Failure)
                : Result<Enrollment>.Success(replacement));
    }

    // The new seat replaces the former one at the same price, so nothing is refunded for it. A
    // transfer made too late to be refunded gives no second chance in a later session (ADR 0227).
    private static Result LeaveForAnotherSession(
        TrainingSession source, Enrollment original, Enrollment replacement, DateTimeOffset now)
        => GiveTheSeatBack(source, original, now, () => original.Withdraw(now, byItsParticipant: true, withRefund: false))
            .Bind(() => original.LinkTransferTo(
                replacement, pastRefundDeadline: !Enrollment.IsBeforeRefundDeadline(source.FirstScheduledStart, now)));

    // Where a seat takes its holder for one occurrence: nowhere when they follow it remotely, and
    // the replacement venue when the occurrence was moved (ADR 0195).
    private static TrainingLocation? PlaceOf(TrainingSession session, TrainingOccurrence occurrence, DeliveryChoice seat)
        => seat == DeliveryChoice.Onsite ? session.Delivery?.At(occurrence.ReplacementVenue).Location : null;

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
            .Bind(() => source.CheckSeatHeld(original.Seat, original.SeatStillHeldOn));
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
            .Bind(() => EndWithItsBreak(session, enrollment, now, () => enrollment.Exclude(motive, author, now)));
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
            .Bind(() => CheckDisciplineWindow(session, now));
    }

    /// <summary>
    /// Whether the session is at a time when a participant can be reprimanded or excluded: a class has
    /// begun, and the session is not over. Both decisions and the reads that offer them ask here.
    /// </summary>
    /// <param name="session">The session the enrollment is for.</param>
    /// <param name="now">The present instant.</param>
    /// <returns>Success, or a refusal: the session is canceled or completed, has not begun, or is over.</returns>
    public static Result CheckDisciplineWindow(TrainingSession session, DateTimeOffset now)
    {
        ArgumentNullException.ThrowIfNull(session);

        return session.EnsureNotFinal().Bind(() =>
        {
            if (session.Status != TrainingSessionStatus.Published || !session.HasBegun(now))
            {
                return Result.Failure(EnrollmentErrorCodes.SessionNotStarted, "The session has not started yet.");
            }

            return session.IsOver(now)
                ? Result.Failure(TrainingSessionErrorCodes.AlreadyOver, "The session has already ended.")
                : Result.Success();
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
            .Bind(() => enrollment.Status.CheckDeparture(session.Status, session.HasBegun(now), !session.IsOver(now)))
            .Bind(() => session.ReleaseRemainingSeats(enrollment.Seat, enrollment.SeatStillHeldOn, now))
            .Bind(() => EndWithItsBreak(session, enrollment, now, () => enrollment.Leave(now)));
    }

    /// <summary>
    /// Withdraws a participant from a session they no longer wish to follow, giving the seat back
    /// and announcing it, so the trainer is told and the participant gets a confirmation (ADR 0136).
    /// Their agreed price is owed back when they withdraw before the refund deadline (ADR 0227).
    /// </summary>
    /// <param name="trainingSession">The session the enrollment is for.</param>
    /// <param name="enrollment">The enrollment to withdraw.</param>
    /// <param name="now">The present instant.</param>
    /// <param name="refundExpected">Whether the participant was told they would be refunded when they decided.</param>
    /// <returns>
    /// Success, or a refusal: the session is canceled or completed, the enrollment no longer holds
    /// a seat, the session's first occurrence has begun, or the refund expected is no longer due.
    /// </returns>
    /// <exception cref="ArgumentException">The enrollment is for another session: a defect of the caller.</exception>
    public static Result Withdraw(
        TrainingSession trainingSession, Enrollment enrollment, DateTimeOffset now, bool refundExpected = false)
        => CheckSeatCanBeGivenBack(trainingSession, enrollment, now)
            .Bind(() => CheckRefundStillDue(trainingSession, enrollment, now, refundExpected))
            .Bind(() => GiveTheSeatBack(trainingSession, enrollment, now, () => enrollment.Withdraw(
                now, byItsParticipant: true, withRefund: IsRefunded(trainingSession, enrollment, now))));

    // Whoever was told of a refund decides again once it is no longer due, before anything changes (ADR 0227).
    private static Result CheckRefundStillDue(
        TrainingSession trainingSession, Enrollment enrollment, DateTimeOffset now, bool refundExpected)
        => refundExpected && !IsRefunded(trainingSession, enrollment, now)
            ? Result.Failure(EnrollmentErrorCodes.RefundNoLongerDue,
                "The refund you were told of is no longer due. You still hold your seat.")
            : Result.Success();

    private static bool IsRefunded(TrainingSession trainingSession, Enrollment enrollment, DateTimeOffset now)
        => !enrollment.AgreedPrice.IsFree && !enrollment.RefundLostByTransfer
           && Enrollment.IsBeforeRefundDeadline(trainingSession.FirstScheduledStart, now);

    /// <summary>
    /// Withdraws the enrollment of an account that was erased, giving the seat back without
    /// announcing a withdrawal the participant never chose (ADR 0127, ADR 0136). It is refunded as
    /// one they chose at that instant would be (ADR 0227).
    /// </summary>
    /// <param name="trainingSession">The session the enrollment is for.</param>
    /// <param name="enrollment">The enrollment to withdraw.</param>
    /// <param name="now">The present instant.</param>
    /// <param name="erasedAt">
    /// When the account was erased, which decides the refund however late the fact arrives, or
    /// <see langword="null"/> when nobody kept it, and the present instant decides.
    /// </param>
    /// <returns>
    /// Success, or a refusal: the session is canceled or completed, the enrollment no longer holds
    /// a seat, or the session's first occurrence has begun.
    /// </returns>
    /// <exception cref="ArgumentException">The enrollment is for another session: a defect of the caller.</exception>
    public static Result WithdrawTheErasedAccount(
        TrainingSession trainingSession, Enrollment enrollment, DateTimeOffset now, DateTimeOffset? erasedAt = null)
        => GiveTheSeatBack(trainingSession, enrollment, now, () => enrollment.Withdraw(
            now, byItsParticipant: false, withRefund: IsRefunded(trainingSession, enrollment, erasedAt ?? now)));

    /// <summary>
    /// Whether the seat of an enrollment can still be given back: the enrollment holds one, and no
    /// class of the session has begun. One that awaits a new date never began, whatever its former
    /// slot (ADR 0183). A withdrawal, a refusal and the roster that offers the refusal all ask here.
    /// </summary>
    /// <param name="trainingSession">The session the enrollment is for.</param>
    /// <param name="enrollment">The enrollment that holds the seat.</param>
    /// <param name="now">The present instant.</param>
    /// <returns>
    /// Success, or a refusal: the session is canceled or completed, the enrollment no longer holds
    /// a seat, or the session has begun.
    /// </returns>
    /// <exception cref="ArgumentException">The enrollment is for another session: a defect of the caller.</exception>
    public static Result CheckSeatCanBeGivenBack(TrainingSession trainingSession, Enrollment enrollment, DateTimeOffset now)
    {
        ArgumentNullException.ThrowIfNull(trainingSession);
        ArgumentNullException.ThrowIfNull(enrollment);

        if (enrollment.TrainingSessionId != trainingSession.Id)
        {
            throw new ArgumentException("The enrollment is for another session.", nameof(enrollment));
        }

        // A session canceled or completed answers first: what became of the seat with it is no
        // longer open to withdrawal or refusal (ADR 0145).
        return trainingSession.EnsureNotFinal().Bind(() =>
        {
            if (enrollment.Status != EnrollmentStatus.Confirmed)
            {
                return Enrollment.NotActive();
            }

            return trainingSession.HasBegun(now)
                ? Result.Failure(EnrollmentErrorCodes.SessionStarted,
                    "The session has begun. An enrollment can no longer be withdrawn or refused.")
                : Result.Success();
        });
    }

    private static Result GiveTheSeatBack(
        TrainingSession trainingSession,
        Enrollment enrollment,
        DateTimeOffset now,
        Func<Result> endEnrollment)
    {
        return CheckSeatCanBeGivenBack(trainingSession, enrollment, now).Bind(() =>
        {
            TrainingOccurrenceId[] occurrencesInTheOtherSeat =
            [
                .. trainingSession.Occurrences
                    .Select(occurrence => occurrence.Id)
                    .Where(occurrenceId => enrollment.SeatOn(occurrenceId) != enrollment.Seat)
            ];

            return trainingSession.ReleaseSeat(enrollment.Seat, occurrencesInTheOtherSeat, now,
                    [.. enrollment.DeclinedOccurrences.Select(declined => declined.TrainingOccurrenceId)])
                .Bind(() => EndWithItsBreak(trainingSession, enrollment, now, endEnrollment));
        });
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
            .Bind(() => enrollment.EnsureTheOccurrenceIsHeld(trainingOccurrenceId))
            .Bind(() => enrollment.EnsureItIsAttended(trainingOccurrenceId))
            .Bind(() => trainingSession.MoveSeat(trainingOccurrenceId, enrollment.SeatOn(trainingOccurrenceId), seat, now,
                day => MemberCommitments.CheckAttendance([(day.Schedule, PlaceOf(trainingSession, day, seat))],
                    appointments ?? [], travelAcknowledgment,
                    trainingSession.Occurrences.Where(other => other.Id != trainingOccurrenceId && other.PostponedAt is null
                            && !enrollment.HasDeclined(other.Id))
                        .Select(other => (other.Schedule, PlaceOf(trainingSession, other, enrollment.SeatOn(other.Id)))),
                    trainingSession.RowVersion)))
            .Bind(() => enrollment.ChangeSeat(trainingOccurrenceId, seat, now));
    }

    /// <summary>
    /// Gives back the seat held for one occurrence moved since the participant enrolled, and records
    /// that they declined it. The enrollment goes on for every other occurrence (ADR 0196).
    /// </summary>
    /// <remarks>
    /// The participant answers the start they were shown. One moved again since asks for a new
    /// answer, and one that awaits a date asks for none. An occurrence that began before it moved
    /// was attended in part, and stays with the enrollment.
    /// </remarks>
    /// <param name="trainingSession">The session the enrollment is for.</param>
    /// <param name="enrollment">The enrollment, which keeps its other seats.</param>
    /// <param name="trainingOccurrenceId">The occurrence declined.</param>
    /// <param name="shownStart">The start the participant was shown when they answered.</param>
    /// <param name="now">The present instant.</param>
    /// <returns>
    /// Success, or a refusal: the session is over, the enrollment holds no seat for the occurrence,
    /// its date changed since, it is held when the participant agreed to, or it has started.
    /// </returns>
    /// <exception cref="ArgumentException">The enrollment is for another session: a defect of the caller.</exception>
    public static Result DeclineOccurrence(
        TrainingSession trainingSession,
        Enrollment enrollment,
        TrainingOccurrenceId trainingOccurrenceId,
        DateTimeOffset shownStart,
        DateTimeOffset now)
    {
        ArgumentNullException.ThrowIfNull(trainingSession);
        ArgumentNullException.ThrowIfNull(enrollment);
        ArgumentNullException.ThrowIfNull(trainingOccurrenceId);

        if (enrollment.TrainingSessionId != trainingSession.Id)
        {
            throw new ArgumentException("The enrollment is for another session.", nameof(enrollment));
        }

        return trainingSession.EnsureNotFinal()
            .Bind(() => enrollment.EnsureTheOccurrenceIsHeld(trainingOccurrenceId))
            .Bind(() => EnsureItMoved(trainingSession, trainingOccurrenceId, enrollment.EnrolledAt, shownStart))
            .Bind(() => DeclinedOccurrence.Create(trainingOccurrenceId, shownStart, now).Match(
                declined => trainingSession.ReleaseOccurrenceSeat(trainingOccurrenceId, enrollment.SeatOn(trainingOccurrenceId), now)
                    .Bind(() => enrollment.DeclineOccurrence(declined)),
                Result.Failure));
    }

    // Refuses an answer to a start the occurrence no longer has, or to one the participant agreed to.
    private static Result EnsureItMoved(
        TrainingSession session, TrainingOccurrenceId occurrenceId, DateTimeOffset enrolledAt, DateTimeOffset shownStart)
    {
        var occurrence = session.Occurrences.SingleOrDefault(day => day.Id == occurrenceId);
        if (occurrence is null)
        {
            return TrainingSession.UnknownOccurrence();
        }

        if (occurrence.AwaitsNewDate || occurrence.Schedule.StartsAt != shownStart)
        {
            return Result.Failure(EnrollmentErrorCodes.ProposalChanged,
                "The date of this class changed since you read it. Review the latest one before answering.");
        }

        return occurrence.InterruptedStart is null
            && OccurrenceReschedule.SlotLeftSince(enrolledAt, occurrence.Reschedules, occurrence.Schedule) is not null
                ? Result.Success()
                : Result.Failure(EnrollmentErrorCodes.NothingToDecline,
                    "Only a class moved since you enrolled, before it began, can be declined.");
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

        return EndWithItsBreak(trainingSession, enrollment, cancellation.CanceledAt,
            () => enrollment.CancelWithItsSession(cancellation.CanceledAt));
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
