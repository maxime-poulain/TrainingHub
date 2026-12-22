using TrainingHub.Shared;
using TrainingHub.Shared.Common.Results;
using TrainingHub.Shared.CQS;
using TrainingHub.Shared.Scheduling.Application.Changes;
using TrainingHub.Shared.Scheduling.Domain;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.EnrollmentAggregate;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.TrainingSessionAggregate;

namespace TrainingHub.DDDWithCqrs.Scheduling.Application.Features.Enrollments.RetractParticipationBreak;

/// <summary>
/// Takes back a request for a break nobody has answered (ADR 0199). Somebody else's enrollment
/// answers exactly what one that does not exist does.
/// </summary>
/// <param name="enrollmentId">The enrollment, which goes on.</param>
public sealed class RetractParticipationBreakCommand(Guid enrollmentId) : ICommand<Result>
{
    /// <summary>The enrollment, which goes on.</summary>
    public Guid EnrollmentId { get; } = enrollmentId;
}

/// <summary>
/// Runs <see cref="RetractParticipationBreakCommand"/>, through the change both stacks share.
/// </summary>
/// <param name="trainingSessionRepository">Where sessions are found and staged.</param>
/// <param name="enrollmentRepository">Where enrollments are found and staged.</param>
/// <param name="currentUserService">The caller.</param>
/// <param name="timeProvider">The clock, read once.</param>
/// <param name="unitOfWork">Scheduling's unit of work (ADR 0114).</param>
public sealed class RetractParticipationBreakCommandHandler(
    ITrainingSessionRepository trainingSessionRepository,
    IEnrollmentRepository enrollmentRepository,
    ICurrentUserService currentUserService,
    TimeProvider timeProvider,
    ISchedulingUnitOfWork unitOfWork)
    : ICommandHandler<RetractParticipationBreakCommand, Result>
{
    /// <summary>
    /// Runs the command.
    /// </summary>
    /// <param name="request">The command.</param>
    /// <param name="cancellationToken">A token to cancel the use case.</param>
    /// <returns>Success, or why it was refused.</returns>
    public async ValueTask<Result> Handle(RetractParticipationBreakCommand request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);

        return await ParticipationBreakChange.RetractAsync(
            trainingSessionRepository,
            enrollmentRepository,
            unitOfWork,
            request.EnrollmentId,
            UserId.Create(currentUserService.UserId),
            timeProvider.GetUtcNow(),
            cancellationToken);
    }
}
