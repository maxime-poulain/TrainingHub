using TrainingHub.Shared;
using TrainingHub.Shared.Application.Accounts;
using TrainingHub.Shared.Common.Results;
using TrainingHub.Shared.CQS;
using TrainingHub.Shared.Scheduling.Application.Changes;
using TrainingHub.Shared.Scheduling.Domain;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.EnrollmentAggregate;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.TrainingSessionAggregate;

namespace TrainingHub.DDDWithCqrs.Scheduling.Application.Features.Enrollments.RequestAccommodations;

/// <summary>
/// Shares the caller's practical needs for a session, in place of any they shared before (ADR 0202).
/// </summary>
/// <param name="enrollmentId">The caller's enrollment.</param>
/// <param name="needs">The names of the needs chosen.</param>
/// <param name="consent">Whether the caller agreed to share them.</param>
public sealed class RequestAccommodationsCommand(Guid enrollmentId, IReadOnlyCollection<string> needs, bool consent) : ICommand<Result>
{
    /// <summary>The enrollment.</summary>
    public Guid EnrollmentId { get; } = enrollmentId;

    /// <summary>The names of the needs chosen.</summary>
    public IReadOnlyCollection<string> Needs { get; } = needs;

    /// <summary>Whether the caller agreed to share them.</summary>
    public bool Consent { get; } = consent;
}

/// <summary>
/// Runs <see cref="RequestAccommodationsCommand"/>, through the change both stacks share.
/// </summary>
/// <param name="trainingSessionRepository">Where sessions are found and staged.</param>
/// <param name="enrollmentRepository">Where enrollments are found and staged.</param>
/// <param name="accounts">Where the caller's account is looked up.</param>
/// <param name="currentUserService">The caller.</param>
/// <param name="timeProvider">The clock, read once.</param>
/// <param name="unitOfWork">Scheduling's unit of work (ADR 0114).</param>
public sealed class RequestAccommodationsCommandHandler(
    ITrainingSessionRepository trainingSessionRepository,
    IEnrollmentRepository enrollmentRepository,
    IAccountSearch accounts,
    ICurrentUserService currentUserService,
    TimeProvider timeProvider,
    ISchedulingUnitOfWork unitOfWork)
    : ICommandHandler<RequestAccommodationsCommand, Result>
{
    /// <summary>
    /// Runs the command.
    /// </summary>
    /// <param name="request">The command.</param>
    /// <param name="cancellationToken">A token to cancel the use case.</param>
    /// <returns>Success, or why the request was refused.</returns>
    public async ValueTask<Result> Handle(RequestAccommodationsCommand request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);

        return await EnrollmentChange.RequestAccommodationsAsync(
            trainingSessionRepository,
            enrollmentRepository,
            unitOfWork,
            accounts,
            request.EnrollmentId,
            request.Needs,
            request.Consent,
            UserId.Create(currentUserService.UserId),
            timeProvider.GetUtcNow(),
            cancellationToken);
    }
}
