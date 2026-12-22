using TrainingHub.Shared.Common;
using TrainingHub.Shared.Common.Errors;
using TrainingHub.Shared.Common.Results;
using TrainingHub.Shared.Scheduling.Domain;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.AttendanceSheetAggregate;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.EnrollmentAggregate;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.EnrollmentAggregate.ValueObjects;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.TrainingSessionAggregate;

namespace TrainingHub.Shared.Scheduling.Application.Changes;

/// <summary>Authorizes the decision maker and commits the two versioned roots together (ADR 0181).</summary>
public static class EnrollmentDiscipline
{
    /// <summary>End the selected enrollment at the instant of the decision.</summary>
    public static Task<Result> ExcludeAsync(
        ITrainingSessionRepository sessions, IEnrollmentRepository enrollments, ISchedulingUnitOfWork unitOfWork,
        ICurrentUserService caller, TimeProvider clock, Guid trainingSessionId, Guid enrollmentId,
        string motive, string? explanation, CancellationToken cancellationToken)
        => ChangeAsync(sessions, enrollments, unitOfWork, caller, clock, trainingSessionId, enrollmentId,
            (session, enrollment, author, trainer, forCenter, now) =>
                ExclusionMotive.Create(motive, explanation).Match(
                    reason => EnrollmentDomainService.Exclude(session, enrollment, author, trainer, forCenter, reason, now),
                    Result.Failure), cancellationToken);

    /// <summary>Record an incident without automatically excluding anyone.</summary>
    public static Task<Result> RecordReprimandAsync(
        ITrainingSessionRepository sessions, IEnrollmentRepository enrollments, ISchedulingUnitOfWork unitOfWork,
        ICurrentUserService caller, TimeProvider clock, Guid trainingSessionId, Guid enrollmentId,
        string severity, string justification, CancellationToken cancellationToken)
        => ChangeAsync(sessions, enrollments, unitOfWork, caller, clock, trainingSessionId, enrollmentId,
            (session, enrollment, author, trainer, forCenter, now) =>
            {
                var errors = new ErrorCollection();
                ReprimandSeverity? grade = null;
                DisciplinaryJustification? reason = null;

                ReprimandSeverity.Create(severity).Switch(value => grade = value, errors.AddErrors);
                DisciplinaryJustification.Create(justification).Switch(value => reason = value, errors.AddErrors);

                return errors.Match(
                    () => EnrollmentDomainService.RecordReprimand(session, enrollment, author, trainer, forCenter,
                        grade!, now, reason!),
                    Result.Failure);
            }, cancellationToken);

    /// <summary>Correct an incident by stable position in the append-only history.</summary>
    public static Task<Result> CorrectReprimandAsync(
        ITrainingSessionRepository sessions, IEnrollmentRepository enrollments, ISchedulingUnitOfWork unitOfWork,
        ICurrentUserService caller, TimeProvider clock, Guid trainingSessionId, Guid enrollmentId,
        int index, string justification, CancellationToken cancellationToken)
        => ChangeAsync(sessions, enrollments, unitOfWork, caller, clock, trainingSessionId, enrollmentId,
            (session, enrollment, author, _, forCenter, now) =>
                DisciplinaryJustification.Create(justification).Match(
                    reason => EnrollmentDomainService.CorrectReprimand(session, enrollment, author, forCenter, index,
                        reason, now), Result.Failure), cancellationToken);

    /// <summary>Record the individual handover or a witnessed response.</summary>
    public static Task<Result> RecordExclusionDocumentAsync(
        ITrainingSessionRepository sessions, IEnrollmentRepository enrollments, ISchedulingUnitOfWork unitOfWork,
        ICurrentUserService caller, TimeProvider clock, Guid trainingSessionId, Guid enrollmentId,
        string action, CancellationToken cancellationToken)
        => ChangeAsync(sessions, enrollments, unitOfWork, caller, clock, trainingSessionId, enrollmentId,
            (session, enrollment, author, trainer, forCenter, now) =>
                HandoverStep.Create(action).Match(
                    step => EnrollmentDomainService.RecordExclusionDocument(session, enrollment, author, trainer, forCenter,
                        step, now), Result.Failure), cancellationToken);

    /// <summary>Restore the participant and any missing attendance rows in the same commit.</summary>
    public static Task<Result> ReinstateAsync(
        ITrainingSessionRepository sessions, IEnrollmentRepository enrollments, IAttendanceSheetRepository sheets,
        ISchedulingUnitOfWork unitOfWork, ICurrentUserService caller, TimeProvider clock,
        Guid trainingSessionId, Guid enrollmentId, string justification, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(sheets);
        return ChangeAsync(sessions, enrollments, unitOfWork, caller, clock, trainingSessionId, enrollmentId,
            (session, enrollment, author, _, forCenter, now) =>
                DisciplinaryJustification.Create(justification).Match(
                    reason => EnrollmentDomainService.Reinstate(session, enrollment, author, forCenter, now, reason),
                    Result.Failure),
            cancellationToken, sheets);
    }

    private static async Task<Result> ChangeAsync(
        ITrainingSessionRepository sessions, IEnrollmentRepository enrollments, ISchedulingUnitOfWork unitOfWork,
        ICurrentUserService caller, TimeProvider clock, Guid trainingSessionId, Guid enrollmentId,
        Func<TrainingSession, Enrollment, UserId, TrainerId?, bool, DateTimeOffset, Result> decide,
        CancellationToken cancellationToken, IAttendanceSheetRepository? restoreSheets = null)
    {
        ArgumentNullException.ThrowIfNull(sessions);
        ArgumentNullException.ThrowIfNull(enrollments);
        ArgumentNullException.ThrowIfNull(unitOfWork);
        ArgumentNullException.ThrowIfNull(caller);
        ArgumentNullException.ThrowIfNull(clock);

        var forCenter = caller.CanActForCenter;
        var trainer = !forCenter && caller.IsTrainer ? TrainerId.Create(caller.TrainerId) : null;
        var now = clock.GetUtcNow();
        var session = await OwnTrainingSessionChange.FindForDisciplineAsync(
            sessions, trainer, forCenter, trainingSessionId, now, cancellationToken);

        var enrollment = session is null
            ? null
            : await enrollments.GetByIdAsync(EnrollmentId.Create(enrollmentId), cancellationToken);
        if (session is null || enrollment is null || enrollment.TrainingSessionId != session.Id)
        {
            return Result.Failure(ErrorCodes.NotFound, EnrollmentChange.EnrollmentNotFound(enrollmentId));
        }

        var result = decide(session, enrollment, UserId.Create(caller.UserId), trainer, forCenter, now);
        return await result.MatchAsync(
            async () =>
            {
                if (restoreSheets is not null)
                {
                    foreach (var sheet in await restoreSheets.GetBySessionAsync(session.Id, cancellationToken))
                    {
                        var previousCount = sheet.Entries.Count;
                        var restoredResult = sheet.RestoreParticipant(enrollment, now);
                        if (restoredResult.Match(() => false, _ => true))
                        {
                            return restoredResult;
                        }

                        if (sheet.Entries.Count != previousCount)
                        {
                            restoreSheets.Update(sheet);
                        }
                    }
                }

                // A concurrent cancellation or schedule change must invalidate this decision too.
                sessions.Update(session);
                enrollments.Update(enrollment);
                try
                {
                    await unitOfWork.SaveChangesAsync(cancellationToken);
                }
                catch (ConcurrencyConflictException)
                {
                    return Result.Failure(ErrorCodes.ConcurrencyConflict, "The session or enrollment changed. Review it again.");
                }
                catch (UniqueConstraintViolationException)
                {
                    return Result.Failure(ErrorCodes.ConcurrencyConflict, "The participant already holds a seat.");
                }

                return Result.Success();
            },
            Result.FailureAsync);
    }
}
