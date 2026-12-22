using TrainingHub.Shared;
using TrainingHub.Shared.Common.Results;
using TrainingHub.Shared.CQS;
using TrainingHub.Shared.Scheduling.Application.Changes;
using TrainingHub.Shared.Scheduling.Domain;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.EnrollmentAggregate;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.TrainingSessionAggregate;

namespace TrainingHub.DDDWithCqrs.Scheduling.Application.Features.Enrollments.ChangeSeat;

/// <summary>
/// Changes the seat the caller holds for one occurrence of a session they enrolled in, from the
/// room to the remote room or back (ADR 0142). Somebody else's enrollment answers exactly what one
/// that does not exist does.
/// </summary>
public sealed class ChangeEnrollmentSeatCommand : ICommand<Result>
{
    /// <summary>The enrollment.</summary>
    public Guid EnrollmentId { get; init; }

    /// <summary>The occurrence the change is for.</summary>
    public Guid TrainingOccurrenceId { get; init; }

    /// <summary>The kind of seat asked for: <c>Onsite</c> or <c>Remote</c>.</summary>
    public string Seat { get; init; } = null!;

    /// <summary>Echo the private reference only after accepting the displayed travel warning.</summary>
    public string? TravelAcknowledgment { get; init; }
}

/// <summary>
/// Runs <see cref="ChangeEnrollmentSeatCommand"/>, through the change both stacks share.
/// </summary>
/// <param name="trainingSessionRepository">Where sessions are found and staged.</param>
/// <param name="enrollmentRepository">Where enrollments are found and staged.</param>
/// <param name="currentUserService">The caller.</param>
/// <param name="timeProvider">The clock, read once.</param>
/// <param name="unitOfWork">Scheduling's unit of work (ADR 0114).</param>
public sealed class ChangeEnrollmentSeatCommandHandler(
    ITrainingSessionRepository trainingSessionRepository,
    IEnrollmentRepository enrollmentRepository,
    ICurrentUserService currentUserService,
    TimeProvider timeProvider,
    ISchedulingUnitOfWork unitOfWork)
    : ICommandHandler<ChangeEnrollmentSeatCommand, Result>
{
    /// <summary>
    /// Runs the command.
    /// </summary>
    /// <param name="request">The command.</param>
    /// <param name="cancellationToken">A token to cancel the use case.</param>
    /// <returns>Success, or why the change was refused.</returns>
    public async ValueTask<Result> Handle(ChangeEnrollmentSeatCommand request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);

        return await EnrollmentChange.ChangeSeatAsync(
            trainingSessionRepository,
            enrollmentRepository,
            unitOfWork,
            request.EnrollmentId,
            request.TrainingOccurrenceId,
            request.Seat,
            UserId.Create(currentUserService.UserId),
            timeProvider.GetUtcNow(),
            cancellationToken,
            currentUserService.IsTrainer ? TrainerId.Create(currentUserService.TrainerId) : null,
            request.TravelAcknowledgment);
    }
}
