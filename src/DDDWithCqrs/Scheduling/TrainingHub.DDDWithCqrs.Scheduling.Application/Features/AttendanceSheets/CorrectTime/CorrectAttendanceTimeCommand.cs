using TrainingHub.Shared.Scheduling.Application.Dtos.Attendance;
using TrainingHub.Shared.CQS;
using TrainingHub.Shared;
using TrainingHub.Shared.Common.Results;
using TrainingHub.Shared.Scheduling.Application.Changes;
using TrainingHub.Shared.Scheduling.Domain;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.AttendanceSheetAggregate;

namespace TrainingHub.DDDWithCqrs.Scheduling.Application.Features.AttendanceSheets.CorrectTime;

/// <summary>Replace a recorded time as an administrator.</summary>
public sealed class CorrectAttendanceTimeCommand : ICommand<Result>
{
    /// <summary>Occurrence on the existing sheet.</summary>
    public required Guid TrainingOccurrenceId { get; init; }

    /// <summary>Enrollment on that sheet.</summary>
    public required Guid EnrollmentId { get; init; }

    /// <summary>Reviewed attendance times.</summary>
    public required CorrectAttendanceTimeRequest Time { get; init; }
}

/// <summary>Load only the sheet and take the author from the caller.</summary>
public sealed class CorrectAttendanceTimeCommandHandler(
    IAttendanceSheetRepository sheets,
    ISchedulingUnitOfWork unitOfWork,
    ICurrentUserService currentUser,
    TimeProvider timeProvider) : ICommandHandler<CorrectAttendanceTimeCommand, Result>
{
    /// <inheritdoc />
    public async ValueTask<Result> Handle(CorrectAttendanceTimeCommand request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        return await AdministrativeAttendanceChange.CorrectTimeAsync(sheets, unitOfWork, UserId.Create(currentUser.UserId),
            request.TrainingOccurrenceId, request.EnrollmentId, request.Time, timeProvider.GetUtcNow(), cancellationToken);
    }
}
