using TrainingHub.Shared;
using TrainingHub.Shared.Common.Results;
using TrainingHub.Shared.Scheduling.Application.Changes;
using TrainingHub.Shared.Scheduling.Domain;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.AttendanceSheetAggregate;
using TrainingHub.Shared.Scheduling.Application.Dtos.Attendance;

namespace TrainingHub.DDD.Scheduling.Application.Services.AttendanceServices;

/// <summary>Administrative corrections bypass trainer ownership and never load a session.</summary>
public interface IAttendanceCorrectionApplicationService
{
    /// <summary>Replace a recorded mark with a confidential reason.</summary>
    Task<Result> CorrectMarkAsync(Guid trainingOccurrenceId, Guid enrollmentId,
        AttendanceCorrectionRequest request, CancellationToken cancellationToken = default);
}

/// <summary>Apply a correction with the administrator's account and the server instant.</summary>
public sealed class AttendanceCorrectionApplicationService(
    IAttendanceSheetRepository sheets,
    ISchedulingUnitOfWork unitOfWork,
    ICurrentUserService currentUser,
    TimeProvider timeProvider) : IAttendanceCorrectionApplicationService
{
    /// <inheritdoc />
    public async Task<Result> CorrectMarkAsync(Guid trainingOccurrenceId, Guid enrollmentId,
        AttendanceCorrectionRequest request, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);
        return await AdministrativeAttendanceChange.CorrectAsync(sheets, unitOfWork, UserId.Create(currentUser.UserId),
            trainingOccurrenceId, enrollmentId, request.ExpectedMark, request.Mark, request.Reason,
            timeProvider.GetUtcNow(), cancellationToken);
    }
}
