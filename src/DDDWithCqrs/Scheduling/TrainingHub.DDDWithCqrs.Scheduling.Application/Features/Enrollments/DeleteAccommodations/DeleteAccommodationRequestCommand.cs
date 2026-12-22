using TrainingHub.Shared;
using TrainingHub.Shared.Common.Results;
using TrainingHub.Shared.CQS;
using TrainingHub.Shared.Scheduling.Application.Changes;
using TrainingHub.Shared.Scheduling.Domain;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.EnrollmentAggregate;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.TrainingSessionAggregate;

namespace TrainingHub.DDDWithCqrs.Scheduling.Application.Features.Enrollments.DeleteAccommodations;

/// <summary>
/// Deletes the practical needs the caller shared for a session (ADR 0202).
/// </summary>
/// <param name="enrollmentId">The caller's enrollment, which goes on.</param>
public sealed class DeleteAccommodationRequestCommand(Guid enrollmentId) : ICommand<Result>
{
    /// <summary>The enrollment.</summary>
    public Guid EnrollmentId { get; } = enrollmentId;
}

/// <summary>
/// Runs <see cref="DeleteAccommodationRequestCommand"/>, through the change both stacks share.
/// </summary>
/// <param name="trainingSessionRepository">Where sessions are found and staged.</param>
/// <param name="enrollmentRepository">Where enrollments are found and staged.</param>
/// <param name="currentUserService">The caller.</param>
/// <param name="unitOfWork">Scheduling's unit of work (ADR 0114).</param>
public sealed class DeleteAccommodationRequestCommandHandler(
    ITrainingSessionRepository trainingSessionRepository,
    IEnrollmentRepository enrollmentRepository,
    ICurrentUserService currentUserService,
    ISchedulingUnitOfWork unitOfWork)
    : ICommandHandler<DeleteAccommodationRequestCommand, Result>
{
    /// <summary>
    /// Runs the command.
    /// </summary>
    /// <param name="request">The command.</param>
    /// <param name="cancellationToken">A token to cancel the use case.</param>
    /// <returns>Success, also when nothing was shared, or why it was not saved.</returns>
    public async ValueTask<Result> Handle(DeleteAccommodationRequestCommand request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);

        return await EnrollmentChange.DeleteAccommodationRequestAsync(
            trainingSessionRepository,
            enrollmentRepository,
            unitOfWork,
            request.EnrollmentId,
            UserId.Create(currentUserService.UserId),
            cancellationToken);
    }
}
