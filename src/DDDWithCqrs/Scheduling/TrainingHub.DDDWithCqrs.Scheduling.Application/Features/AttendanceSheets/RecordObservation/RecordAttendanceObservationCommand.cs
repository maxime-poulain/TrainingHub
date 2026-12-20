using TrainingHub.Shared;
using TrainingHub.Shared.Common.Results;
using TrainingHub.Shared.CQS;
using TrainingHub.Shared.Scheduling.Application.Changes;
using TrainingHub.Shared.Scheduling.Domain;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.AttendanceSheetAggregate;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.TrainingSessionAggregate;

namespace TrainingHub.DDDWithCqrs.Scheduling.Application.Features.AttendanceSheets.RecordObservation;

/// <summary>Append an observation to an entry, independently of any grade.</summary>
public sealed class RecordAttendanceObservationCommand : ICommand<Result>
{
    /// <summary>The session whose sheet the trainer owns.</summary>
    public Guid TrainingSessionId { get; init; }

    /// <summary>The occurrence the observation concerns.</summary>
    public Guid TrainingOccurrenceId { get; init; }

    /// <summary>The participant's enrollment.</summary>
    public Guid EnrollmentId { get; init; }

    /// <summary>The private observation.</summary>
    public string Text { get; init; } = null!;
}

/// <summary>Apply the same change to the trainer's sheet as the classic service.</summary>
public sealed class RecordAttendanceObservationCommandHandler(
    ITrainingSessionRepository trainingSessionRepository,
    IAttendanceSheetRepository sheetRepository,
    ICurrentUserService currentUserService,
    TimeProvider timeProvider,
    ISchedulingUnitOfWork unitOfWork)
    : ICommandHandler<RecordAttendanceObservationCommand, Result>
{
    /// <inheritdoc />
    public async ValueTask<Result> Handle(RecordAttendanceObservationCommand request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        return await AttendanceChange.RecordObservationAsync(trainingSessionRepository, sheetRepository, unitOfWork,
            TrainerId.Create(currentUserService.TrainerId), request.TrainingSessionId, request.TrainingOccurrenceId,
            request.EnrollmentId, request.Text, timeProvider.GetUtcNow(), cancellationToken);
    }
}
