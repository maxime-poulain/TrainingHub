using TrainingHub.Shared;
using TrainingHub.Shared.Common.Results;
using TrainingHub.Shared.CQS;
using TrainingHub.Shared.Scheduling.Application.Changes;
using TrainingHub.Shared.Scheduling.Domain;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.FeedbackAnswerAggregate;

namespace TrainingHub.DDDWithCqrs.Scheduling.Application.Features.FeedbackAnswers.Delete;

/// <summary>
/// Deletes the answer the caller gave to the survey of their session, even once it has closed (ADR 0220).
/// </summary>
/// <param name="enrollmentId">The caller's enrollment.</param>
public sealed class DeleteFeedbackCommand(Guid enrollmentId) : ICommand<Result>
{
    /// <summary>The caller's enrollment.</summary>
    public Guid EnrollmentId { get; } = enrollmentId;
}

/// <summary>
/// Runs <see cref="DeleteFeedbackCommand"/>, through the change both stacks share.
/// </summary>
public sealed class DeleteFeedbackCommandHandler(
    IFeedbackAnswerRepository answers,
    ICurrentUserService currentUserService,
    ISchedulingUnitOfWork unitOfWork)
    : ICommandHandler<DeleteFeedbackCommand, Result>
{
    /// <summary>
    /// Runs the command.
    /// </summary>
    /// <param name="request">The command.</param>
    /// <param name="cancellationToken">A token to cancel the use case.</param>
    /// <returns>Success, or why nothing was deleted.</returns>
    public async ValueTask<Result> Handle(DeleteFeedbackCommand request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);

        return await FeedbackChange.DeleteAsync(
            answers, unitOfWork, request.EnrollmentId, UserId.Create(currentUserService.UserId), cancellationToken);
    }
}
