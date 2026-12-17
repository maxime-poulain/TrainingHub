using TrainingHub.Shared.Common.Results;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.TrainingSessionAggregate;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.TrainingSessionAggregate.ValueObjects;

namespace TrainingHub.Shared.Scheduling.Domain.Aggregates.EnrollmentAggregate;

/// <summary>
/// Enrolls a member in a session and withdraws them from it, changing the session's seats and the
/// enrollment as one — the decision neither aggregate can own.
/// </summary>
/// <remarks>
/// <para>
/// The session owns its capacity and the count of its seats; an enrollment owns who holds one. The
/// invariant between them — the seats a session counts are its active enrollments — belongs to
/// neither, so it is kept here, the way <see cref="TrainingSessionPlanningDomainService"/> keeps a
/// session and its trainer's calendar in step (ADR 0117, ADR 0127). Both aggregates are saved by
/// the use case in one commit; the session's version settles two members racing for the last seat.
/// </para>
/// <para>
/// Static and stateless: the aggregates, the ports that answer a fact, and the present instant
/// arrive as parameters. An enrollment is born and withdrawn through here alone, and a rule holds
/// that nothing else in the product takes or gives back a session's seat.
/// </para>
/// </remarks>
public static class EnrollmentDomainService
{
    /// <summary>
    /// Enrolls a member in a session: takes a seat of the kind asked for and starts the enrollment,
    /// at the session's present price.
    /// </summary>
    /// <param name="trainingSession">The session, published.</param>
    /// <param name="enrollmentId">The identifier of the new enrollment.</param>
    /// <param name="participant">The member enrolling.</param>
    /// <param name="participantAsTrainer">
    /// The trainer the member also is, or <see langword="null"/> when they are nobody's trainer.
    /// </param>
    /// <param name="seat">The kind of seat asked for.</param>
    /// <param name="verification">Whether the member proved their address.</param>
    /// <param name="enrollments">Whether the member already holds a seat in the session.</param>
    /// <param name="now">The present instant.</param>
    /// <param name="cancellationToken">A token to cancel the reads.</param>
    /// <returns>
    /// The enrollment, or a refusal: the member is the session's trainer, has not proved their
    /// address, already holds a seat, or the session refuses the seat — not published, kept for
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
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(trainingSession);
        ArgumentNullException.ThrowIfNull(enrollmentId);
        ArgumentNullException.ThrowIfNull(participant);
        ArgumentNullException.ThrowIfNull(seat);
        ArgumentNullException.ThrowIfNull(verification);
        ArgumentNullException.ThrowIfNull(enrollments);

        if (participantAsTrainer is not null && participantAsTrainer == trainingSession.TrainerId)
        {
            return Result<Enrollment>.Failure(EnrollmentErrorCodes.OwnSession,
                "A trainer does not enroll in their own session.");
        }

        if (!await verification.IsVerifiedAsync(participant, cancellationToken))
        {
            return Result<Enrollment>.Failure(EnrollmentErrorCodes.UnverifiedParticipant,
                "Prove your email address before enrolling: every notice about the session is sent to it.");
        }

        if (await enrollments.HoldsASeatAsync(trainingSession.Id, participant, cancellationToken))
        {
            return Result<Enrollment>.Failure(EnrollmentErrorCodes.AlreadyEnrolled,
                "You already hold a seat in this session.");
        }

        return trainingSession.ReserveSeat(seat, now).Match(
            () => Result<Enrollment>.Success(Enrollment.Start(
                enrollmentId,
                trainingSession.Id,
                participant,
                seat,
                // A session takes seats only once published, and publishing asks for a price.
                trainingSession.Price ?? throw new InvalidOperationException("A published session has no price."),
                now)),
            Result<Enrollment>.Failure);
    }

    /// <summary>
    /// Withdraws a participant from a session they no longer wish to follow, giving the seat back
    /// and announcing it, so the trainer is told and the participant gets a confirmation (ADR 0136).
    /// </summary>
    /// <param name="trainingSession">The session the enrollment is for.</param>
    /// <param name="enrollment">The enrollment to withdraw.</param>
    /// <param name="now">The present instant.</param>
    /// <returns>
    /// Success, or a refusal: the enrollment no longer holds a seat, or the session's first
    /// occurrence has begun.
    /// </returns>
    /// <exception cref="ArgumentException">The enrollment is for another session: a defect of the caller.</exception>
    public static Result Withdraw(TrainingSession trainingSession, Enrollment enrollment, DateTimeOffset now)
        => GiveTheSeatBack(trainingSession, enrollment, now, byItsParticipant: true);

    /// <summary>
    /// Withdraws the enrollment of an account that was erased, giving the seat back without
    /// announcing a withdrawal the participant never chose (ADR 0127, ADR 0136).
    /// </summary>
    /// <param name="trainingSession">The session the enrollment is for.</param>
    /// <param name="enrollment">The enrollment to withdraw.</param>
    /// <param name="now">The present instant.</param>
    /// <returns>
    /// Success, or a refusal: the enrollment no longer holds a seat, or the session's first
    /// occurrence has begun.
    /// </returns>
    /// <exception cref="ArgumentException">The enrollment is for another session: a defect of the caller.</exception>
    public static Result WithdrawTheErasedAccount(TrainingSession trainingSession, Enrollment enrollment, DateTimeOffset now)
        => GiveTheSeatBack(trainingSession, enrollment, now, byItsParticipant: false);

    private static Result GiveTheSeatBack(
        TrainingSession trainingSession,
        Enrollment enrollment,
        DateTimeOffset now,
        bool byItsParticipant)
    {
        ArgumentNullException.ThrowIfNull(trainingSession);
        ArgumentNullException.ThrowIfNull(enrollment);

        if (enrollment.TrainingSessionId != trainingSession.Id)
        {
            throw new ArgumentException("The enrollment is for another session.", nameof(enrollment));
        }

        if (enrollment.Status != ValueObjects.EnrollmentStatus.Confirmed)
        {
            return Enrollment.NotActive();
        }

        if (trainingSession.HasStarted(now))
        {
            return Result.Failure(EnrollmentErrorCodes.SessionStarted,
                "The session has begun: a participant can no longer withdraw from it.");
        }

        return trainingSession.ReleaseSeat(enrollment.Seat).Bind(() => enrollment.Withdraw(now, byItsParticipant));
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
}
