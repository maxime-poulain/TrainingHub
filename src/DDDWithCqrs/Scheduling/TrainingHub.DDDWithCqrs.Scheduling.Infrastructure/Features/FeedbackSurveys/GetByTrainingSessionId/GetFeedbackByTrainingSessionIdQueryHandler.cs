using Microsoft.EntityFrameworkCore;
using TrainingHub.DDDWithCqrs.Scheduling.Application.Features.FeedbackSurveys.GetByTrainingSessionId;
using TrainingHub.Shared;
using TrainingHub.Shared.CQS;
using TrainingHub.Shared.Scheduling.Application.Dtos.Feedback;
using TrainingHub.Shared.Scheduling.Application.Projections;
using TrainingHub.Shared.Scheduling.Domain;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.TrainingSessionAggregate;
using TrainingHub.Shared.Scheduling.Infrastructure.ThirdParty.EfCore;

namespace TrainingHub.DDDWithCqrs.Scheduling.Infrastructure.Features.FeedbackSurveys.GetByTrainingSessionId;

/// <summary>
/// Reads the survey of one of the caller's sessions.
/// </summary>
/// <remarks>
/// The clause on the trainer is part of the query, so a session of somebody else's is not found rather than read
/// and refused (ADR 0122).
/// </remarks>
public sealed class GetFeedbackByTrainingSessionIdQueryHandler(
    SchedulingDbContext schedulingDbContext, ICurrentUserService currentUserService)
    : IQueryHandler<GetFeedbackByTrainingSessionIdQuery, SessionFeedbackDto?>
{
    /// <summary>
    /// Runs the query.
    /// </summary>
    /// <param name="request">The query.</param>
    /// <param name="cancellationToken">A token to cancel the read.</param>
    /// <returns>The results, or <see langword="null"/> when the caller has no such session or it has no survey.</returns>
    public async ValueTask<SessionFeedbackDto?> Handle(
        GetFeedbackByTrainingSessionIdQuery request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);

        var sessionId = TrainingSessionId.Create(request.TrainingSessionId);
        var trainer = TrainerId.Create(currentUserService.TrainerId);
        var answers = schedulingDbContext.FeedbackAnswers.Where(answer => answer.TrainingSessionId == sessionId);

        return await schedulingDbContext.FeedbackSurveys
            .AsNoTracking()
            .Where(survey => survey.TrainingSessionId == sessionId
                && schedulingDbContext.TrainingSessions.Any(session => session.Id == sessionId && session.TrainerId == trainer))
            .Select(survey => FeedbackProjections.ToFeedbackDto(
                survey.ClosesAt,
                answers.Count(),
                answers.Sum(answer => answer.TrainerReview.Stars),
                answers.Sum(answer => answer.TrainingReview.Stars)))
            .FirstOrDefaultAsync(cancellationToken);
    }
}
