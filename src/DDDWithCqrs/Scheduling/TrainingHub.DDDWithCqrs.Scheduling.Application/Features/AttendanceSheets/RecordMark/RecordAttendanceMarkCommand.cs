using TrainingHub.Shared;
using TrainingHub.Shared.Common.Results;
using TrainingHub.Shared.CQS;
using TrainingHub.Shared.Scheduling.Application.Changes;
using TrainingHub.Shared.Scheduling.Domain;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.AttendanceSheetAggregate;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.TrainingSessionAggregate;

namespace TrainingHub.DDDWithCqrs.Scheduling.Application.Features.AttendanceSheets.RecordMark;

/// <summary>
/// Takes, or takes again, the mark of one participant on the caller's sheet (ADR 0145).
/// </summary>
public sealed class RecordAttendanceMarkCommand : ICommand<Result>
{
    /// <summary>The session.</summary>
    public Guid TrainingSessionId { get; init; }

    /// <summary>The occurrence.</summary>
    public Guid TrainingOccurrenceId { get; init; }

    /// <summary>The enrollment the mark is about.</summary>
    public Guid EnrollmentId { get; init; }

    /// <summary>The mark: <c>Present</c>, <c>Late</c> or <c>Absent</c>.</summary>
    public string Mark { get; init; } = null!;
}

/// <summary>
/// Runs <see cref="RecordAttendanceMarkCommand"/>, through the change both stacks share.
/// </summary>
/// <param name="trainingSessionRepository">Where sessions are found.</param>
/// <param name="sheetRepository">Where sheets are found and staged.</param>
/// <param name="currentUserService">The caller, as a trainer.</param>
/// <param name="timeProvider">The clock, read once.</param>
/// <param name="unitOfWork">Scheduling's unit of work (ADR 0114).</param>
public sealed class RecordAttendanceMarkCommandHandler(
    ITrainingSessionRepository trainingSessionRepository,
    IAttendanceSheetRepository sheetRepository,
    ICurrentUserService currentUserService,
    TimeProvider timeProvider,
    ISchedulingUnitOfWork unitOfWork)
    : ICommandHandler<RecordAttendanceMarkCommand, Result>
{
    /// <summary>
    /// Runs the command.
    /// </summary>
    /// <param name="request">The command.</param>
    /// <param name="cancellationToken">A token to cancel the use case.</param>
    /// <returns>Success, or why the mark was refused.</returns>
    public async ValueTask<Result> Handle(RecordAttendanceMarkCommand request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);

        return await AttendanceChange.RecordMarkAsync(
            trainingSessionRepository,
            sheetRepository,
            unitOfWork,
            TrainerId.Create(currentUserService.TrainerId),
            request.TrainingSessionId,
            request.TrainingOccurrenceId,
            request.EnrollmentId,
            UserId.Create(currentUserService.UserId),
            request.Mark,
            timeProvider.GetUtcNow(),
            cancellationToken);
    }
}
