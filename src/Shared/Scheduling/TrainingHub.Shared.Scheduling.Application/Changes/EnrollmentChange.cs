using TrainingHub.Shared.Common;
using TrainingHub.Shared.Common.Errors;
using TrainingHub.Shared.Common.Results;
using TrainingHub.Shared.Scheduling.Domain;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.EnrollmentAggregate;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.TrainingSessionAggregate;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.TrainingSessionAggregate.ValueObjects;

namespace TrainingHub.Shared.Scheduling.Application.Changes;

/// <summary>
/// A member enrolling in a session or withdrawing from it, once for both stacks.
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
/// active enrollments: the member enrolled from another tab, and the answer is the one the check
/// gives.
/// </para>
/// </remarks>
public static class EnrollmentChange
{
    private const string SessionChanged =
        "The session changed while you were enrolling: another member may have taken the last seat. Try again.";

    /// <summary>
    /// Enrolls the caller in a published session.
    /// </summary>
    /// <param name="trainingSessionRepository">Where sessions are found and staged.</param>
    /// <param name="enrollmentRepository">Where enrollments are found and staged.</param>
    /// <param name="participantVerification">Whether the caller proved their address.</param>
    /// <param name="unitOfWork">Scheduling's unit of work.</param>
    /// <param name="enrollmentId">The identifier of the new enrollment.</param>
    /// <param name="trainingSessionId">The session asked for.</param>
    /// <param name="seat">The name of the seat asked for.</param>
    /// <param name="participant">The caller's account.</param>
    /// <param name="participantAsTrainer">The trainer the caller also is, or <see langword="null"/>.</param>
    /// <param name="now">The present instant, read once by the use case.</param>
    /// <param name="cancellationToken">A token to cancel the use case.</param>
    /// <returns>The enrollment, or why it was refused.</returns>
    public static async Task<Result<Enrollment>> EnrollAsync(
        ITrainingSessionRepository trainingSessionRepository,
        IEnrollmentRepository enrollmentRepository,
        IParticipantVerification participantVerification,
        ISchedulingUnitOfWork unitOfWork,
        EnrollmentId enrollmentId,
        Guid trainingSessionId,
        string seat,
        UserId participant,
        TrainerId? participantAsTrainer,
        DateTimeOffset now,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(trainingSessionRepository);
        ArgumentNullException.ThrowIfNull(enrollmentRepository);
        ArgumentNullException.ThrowIfNull(unitOfWork);

        var choiceResult = DeliveryChoice.Create(seat);
        var trainingSession = await trainingSessionRepository.GetPublishedAsync(
            TrainingSessionId.Create(trainingSessionId), cancellationToken);

        if (trainingSession is null)
        {
            return Result<Enrollment>.Failure(ErrorCodes.NotFound, SessionNotFound(trainingSessionId));
        }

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
                cancellationToken),
            Result<Enrollment>.FailureAsync);

        return await enrollmentResult.MatchAsync(
            async enrollment =>
            {
                trainingSessionRepository.Update(trainingSession);
                enrollmentRepository.Add(enrollment);

                try
                {
                    await unitOfWork.SaveChangesAsync(cancellationToken);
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

    /// <summary>
    /// Withdraws the caller from a session they enrolled in.
    /// </summary>
    /// <param name="trainingSessionRepository">Where sessions are found and staged.</param>
    /// <param name="enrollmentRepository">Where enrollments are found and staged.</param>
    /// <param name="unitOfWork">Scheduling's unit of work.</param>
    /// <param name="enrollmentId">The enrollment to withdraw.</param>
    /// <param name="participant">The caller's account.</param>
    /// <param name="now">The present instant, read once by the use case.</param>
    /// <param name="cancellationToken">A token to cancel the use case.</param>
    /// <returns>Success, or why the withdrawal was refused.</returns>
    public static async Task<Result> WithdrawAsync(
        ITrainingSessionRepository trainingSessionRepository,
        IEnrollmentRepository enrollmentRepository,
        ISchedulingUnitOfWork unitOfWork,
        Guid enrollmentId,
        UserId participant,
        DateTimeOffset now,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(trainingSessionRepository);
        ArgumentNullException.ThrowIfNull(enrollmentRepository);
        ArgumentNullException.ThrowIfNull(unitOfWork);

        var enrollment = await FindOwnAsync(enrollmentRepository, participant, enrollmentId, cancellationToken);
        if (enrollment is null)
        {
            return Result.Failure(ErrorCodes.NotFound, EnrollmentNotFound(enrollmentId));
        }

        // A session that took seats was published; one no longer published was canceled since.
        var trainingSession = await trainingSessionRepository.GetPublishedAsync(enrollment.TrainingSessionId, cancellationToken);
        if (trainingSession is null)
        {
            return Result.Failure(TrainingSessionErrorCodes.Canceled, "This session was canceled.");
        }

        return await EnrollmentDomainService.Withdraw(trainingSession, enrollment, now).MatchAsync(
            async () =>
            {
                trainingSessionRepository.Update(trainingSession);
                enrollmentRepository.Update(enrollment);

                try
                {
                    await unitOfWork.SaveChangesAsync(cancellationToken);
                }
                catch (ConcurrencyConflictException)
                {
                    return Result.Failure(ErrorCodes.ConcurrencyConflict,
                        "The session or the enrollment changed while you were withdrawing. Try again.");
                }

                return Result.Success();
            },
            Result.FailureAsync);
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
    public static string EnrollmentNotFound(Guid enrollmentId) => $"Enrollment with id `{enrollmentId}` not found.";

    private static string SessionNotFound(Guid trainingSessionId) =>
        $"No published training session with id `{trainingSessionId}`.";
}
