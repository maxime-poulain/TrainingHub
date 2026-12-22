using TrainingHub.Shared;
using TrainingHub.Shared.Common.Results;
using TrainingHub.Shared.CQS;
using TrainingHub.Shared.Scheduling.Application.Changes;
using TrainingHub.Shared.Scheduling.Application.Dtos.Enrollments;
using TrainingHub.Shared.Scheduling.Domain;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.EnrollmentAggregate;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.TrainingSessionAggregate;

namespace TrainingHub.DDDWithCqrs.Scheduling.Application.Features.Enrollments.RequestParticipationBreak;

/// <summary>
/// Asks for a break from a session the caller stays enrolled in (ADR 0199). Somebody else's enrollment
/// answers exactly what one that does not exist does.
/// </summary>
/// <param name="enrollmentId">The enrollment, which goes on.</param>
/// <param name="requestedBreak">The occurrences to miss and the one to come back for, as the caller read them.</param>
public sealed class RequestParticipationBreakCommand(Guid enrollmentId, ParticipationBreakRequest requestedBreak) : ICommand<Result>
{
    /// <summary>The enrollment, which goes on.</summary>
    public Guid EnrollmentId { get; } = enrollmentId;

    /// <summary>The occurrences to miss and the one to come back for, as the caller read them.</summary>
    public ParticipationBreakRequest RequestedBreak { get; } = requestedBreak;
}

/// <summary>
/// Runs <see cref="RequestParticipationBreakCommand"/>, through the change both stacks share.
/// </summary>
/// <param name="trainingSessionRepository">Where sessions are found and staged.</param>
/// <param name="enrollmentRepository">Where enrollments are found and staged.</param>
/// <param name="currentUserService">The caller.</param>
/// <param name="timeProvider">The clock, read once.</param>
/// <param name="unitOfWork">Scheduling's unit of work (ADR 0114).</param>
public sealed class RequestParticipationBreakCommandHandler(
    ITrainingSessionRepository trainingSessionRepository,
    IEnrollmentRepository enrollmentRepository,
    ICurrentUserService currentUserService,
    TimeProvider timeProvider,
    ISchedulingUnitOfWork unitOfWork)
    : ICommandHandler<RequestParticipationBreakCommand, Result>
{
    /// <summary>
    /// Runs the command.
    /// </summary>
    /// <param name="request">The command.</param>
    /// <param name="cancellationToken">A token to cancel the use case.</param>
    /// <returns>Success, or why it was refused.</returns>
    public async ValueTask<Result> Handle(RequestParticipationBreakCommand request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);

        return await ParticipationBreakChange.RequestAsync(
            trainingSessionRepository,
            enrollmentRepository,
            unitOfWork,
            request.EnrollmentId,
            request.RequestedBreak,
            UserId.Create(currentUserService.UserId),
            timeProvider.GetUtcNow(),
            cancellationToken);
    }
}
