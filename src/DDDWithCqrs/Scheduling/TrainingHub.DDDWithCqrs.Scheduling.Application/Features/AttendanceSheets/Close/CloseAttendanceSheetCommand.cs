using TrainingHub.Shared;
using TrainingHub.Shared.Common.Results;
using TrainingHub.Shared.CQS;
using TrainingHub.Shared.Scheduling.Application.Changes;
using TrainingHub.Shared.Scheduling.Domain;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.AttendanceSheetAggregate;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.TrainingSessionAggregate;

namespace TrainingHub.DDDWithCqrs.Scheduling.Application.Features.AttendanceSheets.Close;

/// <summary>
/// Closes the caller's sheet, which attests that the occurrence was given (ADR 0145).
/// </summary>
public sealed class CloseAttendanceSheetCommand : ICommand<Result>
{
    /// <summary>The session.</summary>
    public Guid TrainingSessionId { get; init; }

    /// <summary>The occurrence.</summary>
    public Guid TrainingOccurrenceId { get; init; }
}

/// <summary>
/// Runs <see cref="CloseAttendanceSheetCommand"/>, through the change both stacks share.
/// </summary>
/// <param name="trainingSessionRepository">Where sessions are found.</param>
/// <param name="sheetRepository">Where sheets are found and staged.</param>
/// <param name="currentUserService">The caller, as a trainer.</param>
/// <param name="timeProvider">The clock, read once.</param>
/// <param name="unitOfWork">Scheduling's unit of work (ADR 0114).</param>
public sealed class CloseAttendanceSheetCommandHandler(
    ITrainingSessionRepository trainingSessionRepository,
    IAttendanceSheetRepository sheetRepository,
    ICurrentUserService currentUserService,
    TimeProvider timeProvider,
    ISchedulingUnitOfWork unitOfWork)
    : ICommandHandler<CloseAttendanceSheetCommand, Result>
{
    /// <summary>
    /// Runs the command.
    /// </summary>
    /// <param name="request">The command.</param>
    /// <param name="cancellationToken">A token to cancel the use case.</param>
    /// <returns>Success, or why the sheet cannot be closed.</returns>
    public async ValueTask<Result> Handle(CloseAttendanceSheetCommand request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);

        return await AttendanceChange.CloseAsync(
            trainingSessionRepository,
            sheetRepository,
            unitOfWork,
            TrainerId.Create(currentUserService.TrainerId),
            request.TrainingSessionId,
            request.TrainingOccurrenceId,
            timeProvider.GetUtcNow(),
            cancellationToken);
    }
}
