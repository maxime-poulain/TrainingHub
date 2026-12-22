using TrainingHub.Shared.Common;
using TrainingHub.Shared.Common.Errors;
using TrainingHub.Shared.Common.Results;
using TrainingHub.Shared.Scheduling.Domain;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.EnrollmentAggregate;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.TrainingSessionAggregate;

namespace TrainingHub.Shared.Scheduling.Application.Changes;

/// <summary>One participant's request to declare an absence.</summary>
public sealed record ReportAbsenceRequest(bool RequestJustification);

/// <summary>Review of a specific pending declaration.</summary>
public sealed record ReviewAbsenceRequest(bool Accepted, DateTimeOffset ReportedAt);

/// <summary>Save advance declarations under both the enrollment and current assignment versions.</summary>
public static class AbsenceChange
{
    /// <summary>Only the holder of the enrollment may report or retract.</summary>
    public static async Task<Result> ChangeAsync(ITrainingSessionRepository sessions, IEnrollmentRepository enrollments,
        ISchedulingUnitOfWork unitOfWork, Guid enrollmentId, Guid occurrenceId, UserId participant,
        ReportAbsenceRequest? request, DateTimeOffset now, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(sessions);
        var enrollment = await EnrollmentChange.FindOwnAsync(enrollments, participant, enrollmentId, cancellationToken);
        if (enrollment is null)
        {
            return Missing();
        }

        var session = await sessions.GetEnrolledInAsync(enrollment.TrainingSessionId, cancellationToken);
        var dayId = TrainingOccurrenceId.Create(occurrenceId);
        if (session is null || !session.Occurrences.Any(day => day.Id == dayId))
        {
            return Missing();
        }

        return await SaveAsync(sessions, enrollments, unitOfWork, session, enrollment,
            enrollment.ChangeAbsence(session, dayId, participant, request?.RequestJustification, now), cancellationToken);
    }

    /// <summary>Only the administration may decide a request for justification.</summary>
    public static async Task<Result> ReviewAsync(ITrainingSessionRepository sessions, IEnrollmentRepository enrollments,
        ISchedulingUnitOfWork unitOfWork, Guid sessionId, Guid occurrenceId, Guid enrollmentId, ICurrentUserService caller,
        ReviewAbsenceRequest request, DateTimeOffset now, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(sessions);
        ArgumentNullException.ThrowIfNull(enrollments);
        ArgumentNullException.ThrowIfNull(request);
        ArgumentNullException.ThrowIfNull(caller);
        if (!caller.CanActForCenter)
        {
            return Missing();
        }

        var enrollment = await enrollments.GetByIdAsync(EnrollmentId.Create(enrollmentId), cancellationToken);
        if (enrollment is null || enrollment.TrainingSessionId.Value != sessionId)
        {
            return Missing();
        }

        var session = await sessions.GetEnrolledInAsync(enrollment.TrainingSessionId, cancellationToken);
        var dayId = TrainingOccurrenceId.Create(occurrenceId);
        if (session is null || !session.Occurrences.Any(day => day.Id == dayId))
        {
            return Missing();
        }

        return await SaveAsync(sessions, enrollments, unitOfWork, session, enrollment,
            enrollment.ReviewAbsence(session, dayId, UserId.Create(caller.UserId), request.ReportedAt, request.Accepted, now), cancellationToken);
    }

    private static Result Missing()
        => Result.Failure(ErrorCodes.NotFound, "No such enrollment or occurrence.");

    private static ValueTask<Result> SaveAsync(ITrainingSessionRepository sessions, IEnrollmentRepository enrollments,
        ISchedulingUnitOfWork unitOfWork, TrainingSession session, Enrollment enrollment, Result result,
        CancellationToken cancellationToken)
        => result.MatchAsync(async () =>
        {
            // An assignment, cancellation or schedule change must invalidate a concurrent declaration.
            sessions.Update(session);
            enrollments.Update(enrollment);
            try
            {
                await unitOfWork.SaveChangesAsync(cancellationToken);
                return Result.Success();
            }
            catch (ConcurrencyConflictException)
            {
                return Result.Failure(ErrorCodes.ConcurrencyConflict, "The session or absence changed. Reload and try again.");
            }
        }, Result.FailureAsync);
}
