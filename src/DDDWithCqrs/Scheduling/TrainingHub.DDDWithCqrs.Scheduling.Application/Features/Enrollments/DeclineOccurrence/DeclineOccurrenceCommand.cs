using TrainingHub.Shared;
using TrainingHub.Shared.Common.Results;
using TrainingHub.Shared.CQS;
using TrainingHub.Shared.Scheduling.Application.Changes;
using TrainingHub.Shared.Scheduling.Domain;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.EnrollmentAggregate;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.TrainingSessionAggregate;

namespace TrainingHub.DDDWithCqrs.Scheduling.Application.Features.Enrollments.DeclineOccurrence;

/// <summary>
/// Declines one occurrence moved since the caller enrolled, keeping the others (ADR 0196). Somebody
/// else's enrollment answers exactly what one that does not exist does.
/// </summary>
/// <param name="enrollmentId">The enrollment, which goes on.</param>
/// <param name="trainingOccurrenceId">The occurrence declined.</param>
/// <param name="expectedStart">The new start the caller was shown.</param>
public sealed class DeclineOccurrenceCommand(Guid enrollmentId, Guid trainingOccurrenceId, DateTimeOffset expectedStart) : ICommand<Result>
{
    /// <summary>The enrollment.</summary>
    public Guid EnrollmentId { get; } = enrollmentId;

    /// <summary>The occurrence declined.</summary>
    public Guid TrainingOccurrenceId { get; } = trainingOccurrenceId;

    /// <summary>The new start the caller was shown.</summary>
    public DateTimeOffset ExpectedStart { get; } = expectedStart;
}

/// <summary>
/// Runs <see cref="DeclineOccurrenceCommand"/>, through the change both stacks share.
/// </summary>
/// <param name="trainingSessionRepository">Where sessions are found and staged.</param>
/// <param name="enrollmentRepository">Where enrollments are found and staged.</param>
/// <param name="currentUserService">The caller.</param>
/// <param name="timeProvider">The clock, read once.</param>
/// <param name="unitOfWork">Scheduling's unit of work (ADR 0114).</param>
public sealed class DeclineOccurrenceCommandHandler(
    ITrainingSessionRepository trainingSessionRepository,
    IEnrollmentRepository enrollmentRepository,
    ICurrentUserService currentUserService,
    TimeProvider timeProvider,
    ISchedulingUnitOfWork unitOfWork)
    : ICommandHandler<DeclineOccurrenceCommand, Result>
{
    /// <summary>
    /// Runs the command.
    /// </summary>
    /// <param name="request">The command.</param>
    /// <param name="cancellationToken">A token to cancel the use case.</param>
    /// <returns>Success, or why the answer was refused.</returns>
    public async ValueTask<Result> Handle(DeclineOccurrenceCommand request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);

        return await EnrollmentChange.DeclineOccurrenceAsync(
            trainingSessionRepository,
            enrollmentRepository,
            unitOfWork,
            request.EnrollmentId,
            request.TrainingOccurrenceId,
            request.ExpectedStart,
            UserId.Create(currentUserService.UserId),
            timeProvider.GetUtcNow(),
            cancellationToken);
    }
}
