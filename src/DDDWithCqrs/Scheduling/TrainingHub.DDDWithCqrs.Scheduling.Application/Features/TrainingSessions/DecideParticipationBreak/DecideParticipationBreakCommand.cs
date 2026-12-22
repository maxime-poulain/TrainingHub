using TrainingHub.Shared;
using TrainingHub.Shared.Common.Results;
using TrainingHub.Shared.CQS;
using TrainingHub.Shared.Scheduling.Application.Changes;
using TrainingHub.Shared.Scheduling.Domain;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.EnrollmentAggregate;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.TrainingSessionAggregate;

namespace TrainingHub.DDDWithCqrs.Scheduling.Application.Features.TrainingSessions.DecideParticipationBreak;

/// <summary>
/// Approves or refuses a participant's request for a break, as the trainer responsible for the session
/// (ADR 0199). Somebody else's session answers exactly what one that does not exist does.
/// </summary>
/// <param name="trainingSessionId">The caller's session.</param>
/// <param name="enrollmentId">The enrollment in that session.</param>
/// <param name="requestedAt">When the request the caller read was made.</param>
/// <param name="approved">Whether the caller approves it.</param>
public sealed class DecideParticipationBreakCommand(
    Guid trainingSessionId, Guid enrollmentId, DateTimeOffset requestedAt, bool approved) : ICommand<Result>
{
    /// <summary>The caller's session.</summary>
    public Guid TrainingSessionId { get; } = trainingSessionId;

    /// <summary>The enrollment in that session.</summary>
    public Guid EnrollmentId { get; } = enrollmentId;

    /// <summary>When the request the caller read was made.</summary>
    public DateTimeOffset RequestedAt { get; } = requestedAt;

    /// <summary>Whether the caller approves it.</summary>
    public bool Approved { get; } = approved;
}

/// <summary>
/// Runs <see cref="DecideParticipationBreakCommand"/>, through the change both stacks share.
/// </summary>
/// <param name="trainingSessionRepository">Where sessions are found and staged.</param>
/// <param name="enrollmentRepository">Where enrollments are found and staged.</param>
/// <param name="currentUserService">The caller.</param>
/// <param name="timeProvider">The clock, read once.</param>
/// <param name="unitOfWork">Scheduling's unit of work (ADR 0114).</param>
public sealed class DecideParticipationBreakCommandHandler(
    ITrainingSessionRepository trainingSessionRepository,
    IEnrollmentRepository enrollmentRepository,
    ICurrentUserService currentUserService,
    TimeProvider timeProvider,
    ISchedulingUnitOfWork unitOfWork)
    : ICommandHandler<DecideParticipationBreakCommand, Result>
{
    /// <summary>
    /// Runs the command.
    /// </summary>
    /// <param name="request">The command.</param>
    /// <param name="cancellationToken">A token to cancel the use case.</param>
    /// <returns>Success, or why it was refused.</returns>
    public async ValueTask<Result> Handle(DecideParticipationBreakCommand request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);

        return await ParticipationBreakChange.DecideAsync(
            trainingSessionRepository,
            enrollmentRepository,
            unitOfWork,
            TrainerId.Create(currentUserService.TrainerId),
            request.TrainingSessionId,
            request.EnrollmentId,
            request.RequestedAt,
            request.Approved,
            timeProvider.GetUtcNow(),
            cancellationToken);
    }
}
