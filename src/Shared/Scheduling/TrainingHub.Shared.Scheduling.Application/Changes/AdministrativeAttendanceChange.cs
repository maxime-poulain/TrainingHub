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

        var correctionResult = AttendanceCorrectionReason.Create(reason).Match(
            justification => sheet.CorrectTaughtMinutesByAdministrator(
                expectedMinutes, minutes, justification, administratorId, now),
            Result.Failure);
        return await AttendanceChange.SaveAsync(sheetRepository, unitOfWork, sheet, correctionResult, cancellationToken);
    }
}
