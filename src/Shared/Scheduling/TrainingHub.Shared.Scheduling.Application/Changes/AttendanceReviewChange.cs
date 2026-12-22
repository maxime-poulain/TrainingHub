using TrainingHub.Shared.Common.Errors;
using TrainingHub.Shared.Common.Results;
using TrainingHub.Shared.Scheduling.Domain;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.AttendanceSheetAggregate;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.AttendanceSheetAggregate.ValueObjects;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.EnrollmentAggregate;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.TrainingSessionAggregate;

namespace TrainingHub.Shared.Scheduling.Application.Changes;

/// <summary>A challenge to the participant's own evidence.</summary>
public sealed record AttendanceReviewRequest(string RequestedMark, bool Appeal);

/// <summary>A decision tied to the request and mark the administrator saw.</summary>
public sealed record AttendanceDecisionRequest(DateTimeOffset RequestedAt, bool Appeal, string ExpectedMark,
    int ExpectedMarkRevision, bool Accepted, string? Reason);

/// <summary>Find the caller's enrollment before looking for a mark.</summary>
public static class AttendanceReviewChange
{
    /// <summary>Submit a request without opening the sheet or changing the mark.</summary>
    public static async Task<Result> RequestAsync(IEnrollmentRepository enrollments, IAttendanceSheetRepository sheets,
        ISchedulingUnitOfWork unitOfWork, Guid enrollmentId, Guid occurrenceId, UserId participant,
        AttendanceReviewRequest request, DateTimeOffset now, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        ArgumentNullException.ThrowIfNull(sheets);
        var enrollment = await EnrollmentChange.FindOwnAsync(enrollments, participant, enrollmentId, cancellationToken);
        var sheet = enrollment is null ? null
            : await sheets.GetByOccurrenceAsync(TrainingOccurrenceId.Create(occurrenceId), cancellationToken);
        if (enrollment is null || sheet is null || enrollment.TrainingSessionId != sheet.TrainingSessionId)
        {
            return Result.Failure(ErrorCodes.NotFound, "No such attendance entry.");
        }

        var result = AttendanceMark.Take(request.RequestedMark).Match(
            mark => sheet.RequestAttendanceReview(enrollment, participant, mark, request.Appeal, now),
            Result.Failure);
        return await AttendanceChange.SaveAsync(sheets, unitOfWork, sheet, result, cancellationToken);
    }
}
