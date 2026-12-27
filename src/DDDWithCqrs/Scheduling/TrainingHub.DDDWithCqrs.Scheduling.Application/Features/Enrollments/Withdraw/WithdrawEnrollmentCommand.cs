using TrainingHub.Shared;
using TrainingHub.Shared.Common.Results;
using TrainingHub.Shared.CQS;
using TrainingHub.Shared.Scheduling.Application.Changes;
using TrainingHub.Shared.Scheduling.Domain;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.EnrollmentAggregate;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.TrainingSessionAggregate;

namespace TrainingHub.DDDWithCqrs.Scheduling.Application.Features.Enrollments.Withdraw;

/// <summary>
/// Withdraws the caller from a session they enrolled in, before it begins (ADR 0127). Somebody
/// else's enrollment answers exactly what one that does not exist does.
/// </summary>
/// <param name="enrollmentId">The enrollment.</param>
/// <param name="refundExpected">Whether the caller was told they would be refunded.</param>
public sealed class WithdrawEnrollmentCommand(Guid enrollmentId, bool refundExpected = false) : ICommand<Result>
{
    /// <summary>The enrollment.</summary>
    public Guid EnrollmentId { get; } = enrollmentId;

    /// <summary>
    /// Whether the caller was told they would be refunded. When they no longer would be, they keep
    /// their seat and decide again (FIN-29).
    /// </summary>
    public bool RefundExpected { get; } = refundExpected;
}

/// <summary>
/// Runs <see cref="WithdrawEnrollmentCommand"/>, through the change both stacks share.
/// </summary>
/// <param name="trainingSessionRepository">Where sessions are found and staged.</param>
/// <param name="enrollmentRepository">Where enrollments are found and staged.</param>
/// <param name="currentUserService">The caller.</param>
/// <param name="timeProvider">The clock, read once.</param>
/// <param name="unitOfWork">Scheduling's unit of work (ADR 0114).</param>
public sealed class WithdrawEnrollmentCommandHandler(
    ITrainingSessionRepository trainingSessionRepository,
    IEnrollmentRepository enrollmentRepository,
    ICurrentUserService currentUserService,
    TimeProvider timeProvider,
    ISchedulingUnitOfWork unitOfWork)
    : ICommandHandler<WithdrawEnrollmentCommand, Result>
{
    /// <summary>
    /// Runs the command.
    /// </summary>
    /// <param name="request">The command.</param>
    /// <param name="cancellationToken">A token to cancel the use case.</param>
    /// <returns>Success, or why the withdrawal was refused.</returns>
    public async ValueTask<Result> Handle(WithdrawEnrollmentCommand request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);

        return await EnrollmentChange.WithdrawAsync(
            trainingSessionRepository,
            enrollmentRepository,
            unitOfWork,
            request.EnrollmentId,
            request.RefundExpected,
            UserId.Create(currentUserService.UserId),
            timeProvider.GetUtcNow(),
            cancellationToken);
    }
}
