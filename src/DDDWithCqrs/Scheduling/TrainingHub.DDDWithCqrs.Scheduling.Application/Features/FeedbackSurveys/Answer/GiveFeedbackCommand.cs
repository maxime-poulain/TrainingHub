using TrainingHub.Shared;
using TrainingHub.Shared.Common.Results;
using TrainingHub.Shared.CQS;
using TrainingHub.Shared.Scheduling.Application.Changes;
using TrainingHub.Shared.Scheduling.Domain;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.AttendanceSheetAggregate;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.EnrollmentAggregate;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.FeedbackSurveyAggregate;

namespace TrainingHub.DDDWithCqrs.Scheduling.Application.Features.FeedbackSurveys.Answer;

/// <summary>
/// Adds the caller's one anonymous answer to the survey of their session (ADR 0204).
/// </summary>
public sealed class GiveFeedbackCommand : ICommand<Result>
{
    /// <summary>The caller's enrollment.</summary>
    public required Guid EnrollmentId { get; init; }

    /// <summary>The four ratings.</summary>
    public required FeedbackRequest Ratings { get; init; }
}

/// <summary>
/// Runs <see cref="GiveFeedbackCommand"/>, through the change both stacks share.
/// </summary>
public sealed class GiveFeedbackCommandHandler(
    IFeedbackSurveyRepository surveys,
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

        return await FeedbackChange.AnswerAsync(enrollments, sheets, surveys, unitOfWork, request.EnrollmentId,
            UserId.Create(currentUserService.UserId), request.Ratings, timeProvider.GetUtcNow(), cancellationToken);
    }
}
