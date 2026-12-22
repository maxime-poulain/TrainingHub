using TrainingHub.Shared.Scheduling.Application.Dtos.Attendance;
using TrainingHub.Shared.Common.Errors;
using TrainingHub.Shared.Common.Results;
using TrainingHub.Shared.Scheduling.Domain;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.AttendanceSheetAggregate;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.AttendanceSheetAggregate.ValueObjects;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.EnrollmentAggregate;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.TrainingSessionAggregate;

namespace TrainingHub.Shared.Scheduling.Application.Changes;

/// <summary>Administrative corrections use only the existing attendance sheet and its version.</summary>
public static class AdministrativeAttendanceChange
{
    /// <summary>Correct a mark on behalf of the authenticated administrator in either stack.</summary>
    public static async Task<Result> CorrectAsync(
        IAttendanceSheetRepository sheetRepository,
        ISchedulingUnitOfWork unitOfWork,
        UserId administratorId,
        Guid trainingOccurrenceId,
        Guid enrollmentId,
        string expectedMark,
        string mark,
        string reason,
        DateTimeOffset now,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(sheetRepository);
        ArgumentNullException.ThrowIfNull(unitOfWork);
        ArgumentNullException.ThrowIfNull(administratorId);

        var sheet = await sheetRepository.GetByOccurrenceAsync(TrainingOccurrenceId.Create(trainingOccurrenceId), cancellationToken);
        if (sheet is null)
        {
            return Result.Failure(ErrorCodes.NotFound, "No attendance sheet exists for this occurrence.");
        }

        var errors = new ErrorCollection();
        AttendanceMark? expected = null;
        AttendanceMark? replacement = null;
        AttendanceCorrectionReason? justification = null;

        AttendanceMark.Take(expectedMark).Switch(value => expected = value, errors.AddErrors);
        AttendanceMark.Take(mark).Switch(value => replacement = value, errors.AddErrors);
        AttendanceCorrectionReason.Create(reason).Switch(value => justification = value, errors.AddErrors);

        var correctionResult = errors.Match(
            () => sheet.CorrectMarkByAdministrator(EnrollmentId.Create(enrollmentId), expected!, replacement!,
                justification!, administratorId, now),
            Result.Failure);
        return await AttendanceChange.SaveAsync(sheetRepository, unitOfWork, sheet, correctionResult, cancellationToken);
    }

    /// <summary>Review the teaching time without changing the original outcome or any mark.</summary>
    public static async Task<Result> CorrectTaughtMinutesAsync(
        IAttendanceSheetRepository sheetRepository, ISchedulingUnitOfWork unitOfWork, UserId administratorId,
        Guid trainingOccurrenceId, int? expectedMinutes, int minutes, string reason,
        DateTimeOffset now, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(sheetRepository);
        ArgumentNullException.ThrowIfNull(unitOfWork);
        ArgumentNullException.ThrowIfNull(administratorId);

        var sheet = await sheetRepository.GetByOccurrenceAsync(TrainingOccurrenceId.Create(trainingOccurrenceId), cancellationToken);
        if (sheet is null)
        {
            return Result.Failure(ErrorCodes.NotFound, "No attendance sheet exists for this occurrence.");
        }

        var errors = new ErrorCollection();
        TaughtMinutes? expected = null;
        TaughtMinutes? replacement = null;
        AttendanceCorrectionReason? justification = null;

        if (expectedMinutes is { } read)
        {
            TaughtMinutes.Create(read).Switch(value => expected = value, errors.AddErrors);
        }

        TaughtMinutes.Create(minutes).Switch(value => replacement = value, errors.AddErrors);
        AttendanceCorrectionReason.Create(reason).Switch(value => justification = value, errors.AddErrors);

        var correctionResult = errors.Match(
            () => sheet.CorrectTaughtMinutesByAdministrator(expected, replacement!, justification!, administratorId, now),
            Result.Failure);
        return await AttendanceChange.SaveAsync(sheetRepository, unitOfWork, sheet, correctionResult, cancellationToken);
    }

    /// <summary>Save the decision and any resulting mark correction together.</summary>
    public static async Task<Result> DecideAsync(IAttendanceSheetRepository sheets, ISchedulingUnitOfWork unitOfWork,
        Guid enrollmentId, Guid occurrenceId, ICurrentUserService caller, AttendanceDecisionRequest request,
        DateTimeOffset now, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        ArgumentNullException.ThrowIfNull(sheets);
        ArgumentNullException.ThrowIfNull(caller);
        var sheet = caller.CanActForCenter
            ? await sheets.GetByOccurrenceAsync(TrainingOccurrenceId.Create(occurrenceId), cancellationToken)
            : null;
        if (sheet is null)
        {
            return Result.Failure(ErrorCodes.NotFound, "No such attendance review.");
        }

        var errors = new ErrorCollection();
        ReviewedMark? expected = null;
        AttendanceCorrectionReason? reason = null;
        ReviewedMark.Create(request.ExpectedMark, request.ExpectedMarkRevision).Switch(value => expected = value, errors.AddErrors);
        if (request.Accepted && request.Reason is not null)
        {
            AttendanceCorrectionReason.Create(request.Reason).Switch(value => reason = value, errors.AddErrors);
        }

        var result = errors.Match(() => sheet.DecideAttendanceReview(EnrollmentId.Create(enrollmentId), expected!,
            request.RequestedAt, request.Appeal, request.Accepted, reason, UserId.Create(caller.UserId), now), Result.Failure);
        return await AttendanceChange.SaveAsync(sheets, unitOfWork, sheet, result, cancellationToken);
    }

    /// <summary>Correct a reviewed timeline on an existing sheet only.</summary>
    public static async Task<Result> CorrectTimeAsync(IAttendanceSheetRepository sheets,
        ISchedulingUnitOfWork unitOfWork, UserId administrator, Guid trainingOccurrenceId, Guid enrollmentId,
        CorrectAttendanceTimeRequest request, DateTimeOffset now, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(sheets);
        ArgumentNullException.ThrowIfNull(request);
        var sheet = await sheets.GetByOccurrenceAsync(TrainingOccurrenceId.Create(trainingOccurrenceId), cancellationToken);
        if (sheet is null)
        {
            return Result.Failure(ErrorCodes.NotFound, "No attendance sheet exists for this occurrence.");
        }

        var result = AttendanceChange.ApplyTime(sheet, enrollmentId, administrator, request.Time, now, request);
        return await AttendanceChange.SaveAsync(sheets, unitOfWork, sheet, result, cancellationToken);
    }
}
