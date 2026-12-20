using TrainingHub.Shared;
using TrainingHub.Shared.Common.Results;
using TrainingHub.Shared.CQS;
using TrainingHub.Shared.Scheduling.Application.Changes;
using TrainingHub.Shared.Scheduling.Domain;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.AttendanceSheetAggregate;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.TrainingSessionAggregate;

namespace TrainingHub.DDDWithCqrs.Scheduling.Application.Features.AttendanceSheets.DeclareTaughtMinutes;

/// <summary>Declare how many minutes of an interrupted occurrence were taught.</summary>
public sealed class DeclareTaughtMinutesCommand : ICommand<Result>
{
    /// <summary>Session owned by the caller.</summary>
    public required Guid TrainingSessionId { get; init; }

    /// <summary>Occurrence on the existing sheet.</summary>
    public required Guid TrainingOccurrenceId { get; init; }

    /// <summary>Minutes of instruction excluding breaks.</summary>
    public required int Minutes { get; init; }
}

/// <summary>Take the author and instant from the authenticated request.</summary>
public sealed class DeclareTaughtMinutesCommandHandler(
    ITrainingSessionRepository trainingSessionRepository,
    IAttendanceSheetRepository sheetRepository,
    ICurrentUserService currentUserService,
    TimeProvider timeProvider,
    ISchedulingUnitOfWork unitOfWork)
    : ICommandHandler<DeclareTaughtMinutesCommand, Result>
{
    /// <inheritdoc />
    public async ValueTask<Result> Handle(DeclareTaughtMinutesCommand request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        return await AttendanceChange.DeclareTaughtMinutesAsync(trainingSessionRepository, sheetRepository, unitOfWork,
            TrainerId.Create(currentUserService.TrainerId), request.TrainingSessionId, request.TrainingOccurrenceId, request.Minutes,
            UserId.Create(currentUserService.UserId), timeProvider.GetUtcNow(), cancellationToken);
    }
}
