using Microsoft.EntityFrameworkCore;
using TrainingHub.Shared.Common.Pagination;
using TrainingHub.Shared.Infrastructure.Pagination;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.FeedbackSurveyAggregate;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.TrainingSessionAggregate;
using TrainingHub.Shared.Scheduling.Infrastructure.ThirdParty.EfCore;

namespace TrainingHub.Shared.Scheduling.Infrastructure.Repositories;

/// <summary>
/// Reads and writes feedback surveys through EF Core.
/// </summary>
public sealed class FeedbackSurveyRepository(SchedulingDbContext schedulingDbContext) : IFeedbackSurveyRepository
{
    /// <inheritdoc />
    public async Task<FeedbackSurvey?> GetBySessionAsync(
        TrainingSessionId trainingSessionId, CancellationToken cancellationToken = default)
        => await schedulingDbContext.FeedbackSurveys
            .FirstOrDefaultAsync(survey => survey.TrainingSessionId == trainingSessionId, cancellationToken)
            .ConfigureAwait(false);

    /// <inheritdoc />
    public async Task<PagedResult<FeedbackSurvey>> GetPageAsync(PageRequest paging, CancellationToken cancellationToken = default)
        => await schedulingDbContext.FeedbackSurveys
            .OrderByDescending(survey => survey.ClosesAt)
            .ThenBy(survey => survey.Id)
            .ToPagedResultAsync(paging, cancellationToken)
            .ConfigureAwait(false);

    /// <inheritdoc />
    public void Add(FeedbackSurvey feedbackSurvey) => schedulingDbContext.FeedbackSurveys.Add(feedbackSurvey);

    /// <inheritdoc />
    public void Update(FeedbackSurvey feedbackSurvey) => schedulingDbContext.MarkRootAsChanged(feedbackSurvey);
}
