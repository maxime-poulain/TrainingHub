using TrainingHub.Shared;
using TrainingHub.Shared.Common.Results;
using TrainingHub.Shared.CQS;
using TrainingHub.Shared.Scheduling.Application.Changes;
using TrainingHub.Shared.Scheduling.Domain;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.AttendanceSheetAggregate;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.EnrollmentAggregate;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.FeedbackAnswerAggregate;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.FeedbackRightAggregate;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.FeedbackSurveyAggregate;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.RemovedAnswerAggregate;

namespace TrainingHub.DDDWithCqrs.Scheduling.Application.Features.FeedbackAnswers.Give;

/// <summary>
/// Records the caller's answer to the survey of their session, or replaces the one they gave (ADR 0220).
/// </summary>
public sealed class GiveFeedbackCommand : ICommand<Result>
{
    /// <summary>The caller's enrollment.</summary>
    public required Guid EnrollmentId { get; init; }

    /// <summary>The review of the trainer and the one of the training.</summary>
    public required FeedbackRequest Reviews { get; init; }
}

/// <summary>
/// Runs <see cref="GiveFeedbackCommand"/>, through the change both stacks share.
/// </summary>
public sealed class GiveFeedbackCommandHandler(
    IFeedbackSurveyRepository surveys,
    IFeedbackAnswerRepository answers,
    IRemovedAnswerRepository removedAnswers,
    IFeedbackRightRepository rights,
    IEnrollmentRepository enrollments,
    IAttendanceSheetRepository sheets,
    ICurrentUserService currentUserService,
    TimeProvider timeProvider,
    ISchedulingUnitOfWork unitOfWork)
    : ICommandHandler<GiveFeedbackCommand, Result>
{
    /// <summary>
    /// Runs the command.
    /// </summary>
    /// <param name="request">The command.</param>
    /// <param name="cancellationToken">A token to cancel the use case.</param>
    /// <returns>Success, or why the answer was refused.</returns>
    public async ValueTask<Result> Handle(GiveFeedbackCommand request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);

        return await FeedbackChange.GiveAsync(enrollments, sheets, surveys, answers, removedAnswers, rights, unitOfWork,
            request.EnrollmentId, UserId.Create(currentUserService.UserId), request.Reviews, timeProvider.GetUtcNow(), cancellationToken);
    }
}
