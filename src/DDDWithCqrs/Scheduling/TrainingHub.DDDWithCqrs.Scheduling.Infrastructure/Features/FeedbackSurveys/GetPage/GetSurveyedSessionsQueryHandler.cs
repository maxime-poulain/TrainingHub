using Microsoft.EntityFrameworkCore;
using TrainingHub.DDDWithCqrs.Scheduling.Application.Features.FeedbackSurveys.GetPage;
using TrainingHub.Shared.Application.Queries;
using TrainingHub.Shared.Common.Pagination;
using TrainingHub.Shared.CQS;
using TrainingHub.Shared.Infrastructure.Pagination;
using TrainingHub.Shared.Scheduling.Application.Dtos.Feedback;
using TrainingHub.Shared.Scheduling.Application.Projections;
using TrainingHub.Shared.Scheduling.Infrastructure.ThirdParty.EfCore;

namespace TrainingHub.DDDWithCqrs.Scheduling.Infrastructure.Features.FeedbackSurveys.GetPage;

/// <summary>
/// Reads one page of the surveys with the dates of their sessions, columns projected.
/// </summary>
public sealed class GetSurveyedSessionsQueryHandler(
    SchedulingDbContext schedulingDbContext, ITrainingTitleQuery titles)
    : IQueryHandler<GetSurveyedSessionsQuery, PagedResult<SurveyedSessionDto>>
{
    /// <summary>
    /// Runs the query.
    /// </summary>
    /// <param name="request">The query.</param>
    /// <param name="cancellationToken">A token to cancel the read.</param>
    /// <returns>The page.</returns>
    public async ValueTask<PagedResult<SurveyedSessionDto>> Handle(
        GetSurveyedSessionsQuery request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);

        var page = await schedulingDbContext.FeedbackSurveys
            .AsNoTracking()
            .Join(schedulingDbContext.TrainingSessions,
                survey => survey.TrainingSessionId, session => session.Id, (survey, session) => new
                {
                    survey,
                    session,
                    answers = schedulingDbContext.FeedbackAnswers.Where(answer => answer.TrainingSessionId == session.Id)
                })
            .OrderByDescending(row => row.survey.ClosesAt)
            .ThenBy(row => row.survey.Id)
            .ToPagedResultAsync(row => new SurveyedSessionDto
            {
                TrainingSessionId = row.session.Id.Value,
                TrainingId = row.session.TrainingId.Value,
                StartsAt = row.session.Occurrences.Min(occurrence => occurrence.Schedule.StartsAt),
                EndsAt = row.session.Occurrences.Max(occurrence => occurrence.Schedule.EndsAt),
                Feedback = FeedbackProjections.ToFeedbackDto(
                    row.survey.ClosesAt,
                    row.answers.Count(),
                    row.answers.Sum(answer => answer.TrainerReview.Stars),
                    row.answers.Sum(answer => answer.TrainingReview.Stars))
            }, request.Paging, cancellationToken);

        return await page.WithTitlesAsync(titles, cancellationToken);
    }
}
