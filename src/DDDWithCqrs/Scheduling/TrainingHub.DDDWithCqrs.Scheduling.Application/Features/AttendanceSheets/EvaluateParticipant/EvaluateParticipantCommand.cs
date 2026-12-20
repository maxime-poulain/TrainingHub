using TrainingHub.Shared;
using TrainingHub.Shared.Common.Results;
using TrainingHub.Shared.CQS;
using TrainingHub.Shared.Scheduling.Application.Changes;
using TrainingHub.Shared.Scheduling.Domain;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.AttendanceSheetAggregate;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.TrainingSessionAggregate;

namespace TrainingHub.DDDWithCqrs.Scheduling.Application.Features.AttendanceSheets.EvaluateParticipant;

/// <summary>
/// Records or amends an assessment for one attendee (ADR 0167).
/// </summary>
public sealed class EvaluateParticipantCommand : ICommand<Result>
{
    /// <summary>The session.</summary>
    public Guid TrainingSessionId { get; init; }

    /// <summary>The occurrence.</summary>
    public Guid TrainingOccurrenceId { get; init; }

    /// <summary>The enrollment the evaluation is about.</summary>
    public Guid EnrollmentId { get; init; }

    /// <summary>Grade out of ten, including zero.</summary>
    public required int Score { get; init; }

    /// <summary>Explanation of the score or conduct.</summary>
    public string? Comment { get; init; }

    /// <summary>Observed conduct for this occurrence alone.</summary>
    public IReadOnlyList<string> Motives { get; init; } = [];
}

/// <summary>
/// Runs <see cref="EvaluateParticipantCommand"/>, through the change both stacks share.
/// </summary>
/// <param name="trainingSessionRepository">Where sessions are found.</param>
/// <param name="sheetRepository">Where sheets are found and staged.</param>
/// <param name="currentUserService">The caller, as a trainer.</param>
/// <param name="timeProvider">The clock, read once.</param>
/// <param name="unitOfWork">Scheduling's unit of work (ADR 0114).</param>
public sealed class EvaluateParticipantCommandHandler(
    ITrainingSessionRepository trainingSessionRepository,
    IAttendanceSheetRepository sheetRepository,
    ICurrentUserService currentUserService,
    TimeProvider timeProvider,
    ISchedulingUnitOfWork unitOfWork)
    : ICommandHandler<EvaluateParticipantCommand, Result>
{
    /// <summary>
    /// Runs the command.
    /// </summary>
    /// <param name="request">The command.</param>
    /// <param name="cancellationToken">A token to cancel the use case.</param>
    /// <returns>Success, or why the evaluation was refused.</returns>
    public async ValueTask<Result> Handle(EvaluateParticipantCommand request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);

        return await AttendanceChange.EvaluateAsync(
            trainingSessionRepository,
            sheetRepository,
            unitOfWork,
            TrainerId.Create(currentUserService.TrainerId),
            request.TrainingSessionId,
            request.TrainingOccurrenceId,
            request.EnrollmentId,
            request.Score,
            request.Comment,
            request.Motives,
            timeProvider.GetUtcNow(),
            cancellationToken);
    }
}
