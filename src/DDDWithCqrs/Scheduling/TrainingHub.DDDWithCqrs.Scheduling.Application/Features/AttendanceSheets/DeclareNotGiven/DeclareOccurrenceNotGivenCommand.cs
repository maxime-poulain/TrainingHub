using TrainingHub.Shared;
using TrainingHub.Shared.Common.Results;
using TrainingHub.Shared.CQS;
using TrainingHub.Shared.Scheduling.Application.Changes;
using TrainingHub.Shared.Scheduling.Domain;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.AttendanceSheetAggregate;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.TrainingSessionAggregate;

namespace TrainingHub.DDDWithCqrs.Scheduling.Application.Features.AttendanceSheets.DeclareNotGiven;

/// <summary>
/// Declares, on the caller's sheet, that the occurrence was not given (ADR 0145).
/// </summary>
public sealed class DeclareOccurrenceNotGivenCommand : ICommand<Result>
{
    /// <summary>The session.</summary>
    public Guid TrainingSessionId { get; init; }

    /// <summary>The occurrence.</summary>
    public Guid TrainingOccurrenceId { get; init; }

    /// <summary>Why: <c>TrainerUnavailable</c>, <c>VenueUnavailable</c> or <c>Other</c>.</summary>
    public string Cause { get; init; } = null!;

    /// <summary>What the trainer wants to add, or <see langword="null"/>.</summary>
    public string? Note { get; init; }
}

/// <summary>
/// Runs <see cref="DeclareOccurrenceNotGivenCommand"/>, through the change both stacks share.
/// </summary>
/// <param name="trainingSessionRepository">Where sessions are found.</param>
/// <param name="sheetRepository">Where sheets are found and staged.</param>
/// <param name="currentUserService">The caller, as a trainer.</param>
/// <param name="timeProvider">The clock, read once.</param>
/// <param name="unitOfWork">Scheduling's unit of work (ADR 0114).</param>
public sealed class DeclareOccurrenceNotGivenCommandHandler(
    ITrainingSessionRepository trainingSessionRepository,
    IAttendanceSheetRepository sheetRepository,
    ICurrentUserService currentUserService,
    TimeProvider timeProvider,
    ISchedulingUnitOfWork unitOfWork)
    : ICommandHandler<DeclareOccurrenceNotGivenCommand, Result>
{
    /// <summary>
    /// Runs the command.
    /// </summary>
    /// <param name="request">The command.</param>
    /// <param name="cancellationToken">A token to cancel the use case.</param>
    /// <returns>Success, or why the declaration was refused.</returns>
    public async ValueTask<Result> Handle(DeclareOccurrenceNotGivenCommand request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);

        return await AttendanceChange.DeclareNotGivenAsync(
            trainingSessionRepository,
            sheetRepository,
            unitOfWork,
            TrainerId.Create(currentUserService.TrainerId),
            request.TrainingSessionId,
            request.TrainingOccurrenceId,
            request.Cause,
            request.Note,
            timeProvider.GetUtcNow(),
            cancellationToken);
    }
}
