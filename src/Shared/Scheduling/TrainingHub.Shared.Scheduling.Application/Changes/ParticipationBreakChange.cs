using TrainingHub.Shared.Common.Errors;
using TrainingHub.Shared.Common.Results;
using TrainingHub.Shared.Scheduling.Application.Dtos.Enrollments;
using TrainingHub.Shared.Scheduling.Domain;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.EnrollmentAggregate;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.EnrollmentAggregate.ValueObjects;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.TrainingSessionAggregate;

namespace TrainingHub.Shared.Scheduling.Application.Changes;

/// <summary>
/// The breaks a participant asks for and a trainer answers, once for both stacks (ADR 0199).
/// </summary>
/// <remarks>
/// Every change writes the session with the enrollment, although only the enrollment changes: a
/// class moved or called off at the same moment then wins or loses as a whole.
/// </remarks>
public static class ParticipationBreakChange
{
    private const string LostRace = "The session or the enrollment changed at the same time. Review the latest dates and try again.";

    /// <summary>Asks for a break from the caller's own enrollment.</summary>
    /// <param name="sessions">Where sessions are found and staged.</param>
    /// <param name="enrollments">Where enrollments are found and staged.</param>
    /// <param name="unitOfWork">Scheduling's unit of work.</param>
    /// <param name="enrollmentId">The caller's enrollment.</param>
    /// <param name="request">The occurrences to miss and the one the caller comes back for, as they read them.</param>
    /// <param name="participant">The caller's account.</param>
    /// <param name="now">The present instant, read once by the use case.</param>
    /// <param name="cancellationToken">A token to cancel the use case.</param>
    /// <returns>Success, or why the request was refused.</returns>
    public static Task<Result> RequestAsync(
        ITrainingSessionRepository sessions,
        IEnrollmentRepository enrollments,
        ISchedulingUnitOfWork unitOfWork,
        Guid enrollmentId,
        ParticipationBreakRequest request,
        UserId participant,
        DateTimeOffset now,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);

        return EnrollmentChange.ChangeOwnAsync(sessions, enrollments, unitOfWork, enrollmentId, participant,
            (session, enrollment) => Task.FromResult(AsShown(request).Match(
                shown => EnrollmentDomainService.RequestBreak(session, enrollment, shown[..^1], shown[^1], now),
                Result.Failure)),
            LostRace, cancellationToken);
    }

    /// <summary>Takes back the caller's request while nobody has answered it.</summary>
    /// <param name="sessions">Where sessions are found and staged.</param>
    /// <param name="enrollments">Where enrollments are found and staged.</param>
    /// <param name="unitOfWork">Scheduling's unit of work.</param>
    /// <param name="enrollmentId">The caller's enrollment.</param>
    /// <param name="participant">The caller's account.</param>
    /// <param name="now">The present instant, read once by the use case.</param>
    /// <param name="cancellationToken">A token to cancel the use case.</param>
    /// <returns>Success, or why it was refused.</returns>
    public static Task<Result> RetractAsync(
        ITrainingSessionRepository sessions,
        IEnrollmentRepository enrollments,
        ISchedulingUnitOfWork unitOfWork,
        Guid enrollmentId,
        UserId participant,
        DateTimeOffset now,
        CancellationToken cancellationToken)
        => EnrollmentChange.ChangeOwnAsync(sessions, enrollments, unitOfWork, enrollmentId, participant,
            (session, enrollment) => Task.FromResult(EnrollmentDomainService.RetractBreak(session, enrollment, now)),
            LostRace, cancellationToken);

    /// <summary>Brings the caller back for the occurrences of their break that have not begun.</summary>
    /// <param name="sessions">Where sessions are found and staged.</param>
    /// <param name="enrollments">Where enrollments are found and staged.</param>
    /// <param name="unitOfWork">Scheduling's unit of work.</param>
    /// <param name="enrollmentId">The caller's enrollment.</param>
    /// <param name="participant">The caller's account.</param>
    /// <param name="now">The present instant, read once by the use case.</param>
    /// <param name="cancellationToken">A token to cancel the use case.</param>
    /// <returns>Success, or why it was refused.</returns>
    public static Task<Result> ReturnAsync(
        ITrainingSessionRepository sessions,
        IEnrollmentRepository enrollments,
        ISchedulingUnitOfWork unitOfWork,
        Guid enrollmentId,
        UserId participant,
        DateTimeOffset now,
        CancellationToken cancellationToken)
        => EnrollmentChange.ChangeOwnAsync(sessions, enrollments, unitOfWork, enrollmentId, participant,
            (session, enrollment) => Task.FromResult(EnrollmentDomainService.ReturnFromBreak(session, enrollment, now)),
            LostRace, cancellationToken);

    /// <summary>Answers a participant's request, for the trainer responsible for the session alone.</summary>
    /// <param name="sessions">Where sessions are found and staged.</param>
    /// <param name="enrollments">Where enrollments are found and staged.</param>
    /// <param name="unitOfWork">Scheduling's unit of work.</param>
    /// <param name="trainer">The caller.</param>
    /// <param name="trainingSessionId">The caller's session.</param>
    /// <param name="enrollmentId">The enrollment in that session.</param>
    /// <param name="requestedAt">When the request the caller read was made.</param>
    /// <param name="approved">Whether they approve it.</param>
    /// <param name="now">The present instant, read once by the use case.</param>
    /// <param name="cancellationToken">A token to cancel the use case.</param>
    /// <returns>Success, or why the answer was refused.</returns>
    public static async Task<Result> DecideAsync(
        ITrainingSessionRepository sessions,
        IEnrollmentRepository enrollments,
        ISchedulingUnitOfWork unitOfWork,
        TrainerId trainer,
        Guid trainingSessionId,
        Guid enrollmentId,
        DateTimeOffset requestedAt,
        bool approved,
        DateTimeOffset now,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(enrollments);

        var changeResult = await OwnTrainingSessionChange.ActAsync(sessions, unitOfWork, trainer, trainingSessionId,
            async session =>
            {
                var enrollment = await enrollments.GetByIdAsync(EnrollmentId.Create(enrollmentId), cancellationToken);
                if (enrollment is null || enrollment.TrainingSessionId != session.Id)
                {
                    return Result.Failure(ErrorCodes.NotFound, EnrollmentChange.EnrollmentNotFound(enrollmentId));
                }

                return EnrollmentDomainService.DecideBreak(session, enrollment, trainer, requestedAt, approved, now)
                    .Tap(() => enrollments.Update(enrollment));
            },
            cancellationToken);

        return changeResult.Match(_ => Result.Success(), Result.Failure);
    }

    // The occurrences to miss, then the one the caller comes back for.
    private static Result<BreakOccurrence[]> AsShown(ParticipationBreakRequest request)
        => request.Occurrences.Append(request.ReturnOccurrence).Aggregate(
            Result<BreakOccurrence[]>.Success<BreakOccurrence[]>([]),
            (shownResult, occurrence) => shownResult.Bind(shown => BreakOccurrence
                .Create(TrainingOccurrenceId.Create(occurrence.TrainingOccurrenceId), occurrence.ExpectedStart)
                .Bind(added => Result<BreakOccurrence[]>.Success<BreakOccurrence[]>([.. shown, added]))));
}
