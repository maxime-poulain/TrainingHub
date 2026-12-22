using TrainingHub.Shared;
using TrainingHub.Shared.Common.Results;
using TrainingHub.Shared.CQS;
using TrainingHub.Shared.Scheduling.Application.Changes;
using TrainingHub.Shared.Scheduling.Domain;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.AttendanceSheetAggregate;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.EnrollmentAggregate;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.MakeUpAggregate;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.TrainingSessionAggregate;

namespace TrainingHub.DDDWithCqrs.Scheduling.Application.Features.AttendanceSheets.Open;

/// <summary>
/// Opens the attendance sheet of one occurrence of the caller's session, for the caller to take (ADR 0145).
/// Opening a sheet that is already open succeeds.
/// </summary>
public sealed class OpenAttendanceSheetCommand : ICommand<Result>
{
    /// <summary>The session.</summary>
    public Guid TrainingSessionId { get; init; }

    /// <summary>The occurrence.</summary>
    public Guid TrainingOccurrenceId { get; init; }
}

/// <summary>
/// Runs <see cref="OpenAttendanceSheetCommand"/>, through the change both stacks share.
/// </summary>
/// <param name="trainingSessionRepository">Where sessions are found.</param>
/// <param name="enrollmentRepository">Where the participants of a session are found.</param>
/// <param name="sheetRepository">Where sheets are found and staged.</param>
/// <param name="makeUpRepository">Where the guests of a class are found (ADR 0200).</param>
/// <param name="currentUserService">The caller, as a trainer.</param>
/// <param name="timeProvider">The clock, read once.</param>
/// <param name="unitOfWork">Scheduling's unit of work (ADR 0114).</param>
public sealed class OpenAttendanceSheetCommandHandler(
    ITrainingSessionRepository trainingSessionRepository,
    IEnrollmentRepository enrollmentRepository,
    IAttendanceSheetRepository sheetRepository,
    IMakeUpRepository makeUpRepository,
    ICurrentUserService currentUserService,
    TimeProvider timeProvider,
    ISchedulingUnitOfWork unitOfWork)
    : ICommandHandler<OpenAttendanceSheetCommand, Result>
{
    /// <summary>
    /// Runs the command.
    /// </summary>
    /// <param name="request">The command.</param>
    /// <param name="cancellationToken">A token to cancel the use case.</param>
    /// <returns>Success, or why the sheet cannot be opened.</returns>
    public async ValueTask<Result> Handle(OpenAttendanceSheetCommand request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);

        return await AttendanceChange.OpenAsync(
            trainingSessionRepository,
            enrollmentRepository,
            sheetRepository,
            makeUpRepository,
            unitOfWork,
            TrainerId.Create(currentUserService.TrainerId),
            request.TrainingSessionId,
            request.TrainingOccurrenceId,
            timeProvider.GetUtcNow(),
            cancellationToken);
    }
}
