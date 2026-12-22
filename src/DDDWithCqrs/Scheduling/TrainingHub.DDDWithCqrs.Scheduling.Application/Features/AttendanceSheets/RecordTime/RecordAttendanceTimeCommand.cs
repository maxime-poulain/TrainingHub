using TrainingHub.Shared.Scheduling.Application.Dtos.Attendance;
using TrainingHub.Shared;
using TrainingHub.Shared.Common.Results;
using TrainingHub.Shared.CQS;
using TrainingHub.Shared.Scheduling.Application.Changes;
using TrainingHub.Shared.Scheduling.Domain;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.AttendanceSheetAggregate;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.TrainingSessionAggregate;

namespace TrainingHub.DDDWithCqrs.Scheduling.Application.Features.AttendanceSheets.RecordTime;

/// <summary>Record time to an entry, independently of any grade.</summary>
public sealed class RecordAttendanceTimeCommand : ICommand<Result>
{
    /// <summary>The session whose sheet the trainer owns.</summary>
    public Guid TrainingSessionId { get; init; }

    /// <summary>The occurrence the observation concerns.</summary>
    public Guid TrainingOccurrenceId { get; init; }

    /// <summary>The participant's enrollment.</summary>
    public Guid EnrollmentId { get; init; }

    /// <summary>The time evidence.</summary>
    public required AttendanceTimeRequest Time { get; init; }
}

/// <summary>Apply the same change to the trainer's sheet as the classic service.</summary>
public sealed class RecordAttendanceTimeCommandHandler(
    ITrainingSessionRepository trainingSessionRepository,
    IAttendanceSheetRepository sheetRepository,
    ICurrentUserService currentUserService,
    TimeProvider timeProvider,
    ISchedulingUnitOfWork unitOfWork)
    : ICommandHandler<RecordAttendanceTimeCommand, Result>
{
    /// <inheritdoc />
    public async ValueTask<Result> Handle(RecordAttendanceTimeCommand request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        return await AttendanceChange.RecordTimeAsync(trainingSessionRepository, sheetRepository, unitOfWork,
            TrainerId.Create(currentUserService.TrainerId), request.TrainingSessionId, request.TrainingOccurrenceId,
            request.EnrollmentId, UserId.Create(currentUserService.UserId), request.Time, timeProvider.GetUtcNow(), cancellationToken);
    }
}
