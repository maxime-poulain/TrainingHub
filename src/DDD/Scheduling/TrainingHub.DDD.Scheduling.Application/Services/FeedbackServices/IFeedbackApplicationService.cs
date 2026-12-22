using TrainingHub.Shared.Common.Pagination;
using TrainingHub.Shared.Common.Results;
using TrainingHub.Shared.Scheduling.Application.Changes;
using TrainingHub.Shared.Scheduling.Application.Dtos.Feedback;

namespace TrainingHub.DDD.Scheduling.Application.Services.FeedbackServices;

/// <summary>What participants think of a completed session: collected anonymously, read as averages (ADR 0204).</summary>
public interface IFeedbackApplicationService
{
    /// <summary>
    /// Adds the caller's one answer to the survey of their session.
    /// </summary>
    /// <param name="enrollmentId">The caller's enrollment.</param>
    /// <param name="request">The four ratings.</param>
    /// <param name="cancellationToken">A token to cancel the use case.</param>
    /// <returns>Success, or why the answer was refused. Somebody else's enrollment is not found.</returns>
    Task<Result> AnswerAsync(Guid enrollmentId, FeedbackRequest request, CancellationToken cancellationToken = default);

    /// <summary>
    /// Reads what can be shown of the survey of one of the caller's sessions.
    /// </summary>
    /// <param name="trainingSessionId">The session.</param>
    /// <param name="cancellationToken">A token to cancel the read.</param>
    /// <returns>The results. A session without a survey and somebody else's session are not found.</returns>
    Task<Result<SessionFeedbackDto>> GetByTrainingSessionIdAsync(
        Guid trainingSessionId, CancellationToken cancellationToken = default);

    /// <summary>
    /// Reads one page of every surveyed session for the administration, the latest survey to close first.
    /// </summary>
    /// <param name="paging">The page asked for.</param>
    /// <param name="cancellationToken">A token to cancel the read.</param>
    /// <returns>The page.</returns>
    Task<PagedResult<SurveyedSessionDto>> GetPageAsync(PageRequest paging, CancellationToken cancellationToken = default);
}
