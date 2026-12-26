using TrainingHub.Shared.Common.Pagination;
using TrainingHub.Shared.Common.Results;
using TrainingHub.Shared.Scheduling.Application.Changes;
using TrainingHub.Shared.Scheduling.Application.Dtos.Feedback;

namespace TrainingHub.DDD.Scheduling.Application.Services.FeedbackServices;

/// <summary>What participants think of a completed session: their own answers, and the averages (ADR 0220).</summary>
public interface IFeedbackApplicationService
{
    /// <summary>
    /// Records the caller's answer to the survey of their session, or replaces the one they gave.
    /// </summary>
    /// <param name="enrollmentId">The caller's enrollment.</param>
    /// <param name="request">The review of the trainer and the one of the training.</param>
    /// <param name="cancellationToken">A token to cancel the use case.</param>
    /// <returns>Success, or why the answer was refused. Somebody else's enrollment is not found.</returns>
    Task<Result> GiveAsync(Guid enrollmentId, FeedbackRequest request, CancellationToken cancellationToken = default);

    /// <summary>
    /// Reads back the answer the caller gave.
    /// </summary>
    /// <param name="enrollmentId">The caller's enrollment.</param>
    /// <param name="cancellationToken">A token to cancel the read.</param>
    /// <returns>The answer. One never given and somebody else's are not found.</returns>
    Task<Result<FeedbackAnswerDto>> GetOwnByEnrollmentIdAsync(Guid enrollmentId, CancellationToken cancellationToken = default);

    /// <summary>
    /// Reads the caller's own right to answer surveys: their active warnings, and until when it is suspended.
    /// </summary>
    /// <param name="cancellationToken">A token to cancel the read.</param>
    /// <returns>The right, with nothing against a member who was never warned.</returns>
    Task<FeedbackRightDto> GetOwnRightAsync(CancellationToken cancellationToken = default);

    /// <summary>
    /// Deletes the answer the caller gave, even once the survey has closed.
    /// </summary>
    /// <param name="enrollmentId">The caller's enrollment.</param>
    /// <param name="cancellationToken">A token to cancel the use case.</param>
    /// <returns>Success, or why nothing was deleted. Somebody else's answer is not found.</returns>
    Task<Result> DeleteAsync(Guid enrollmentId, CancellationToken cancellationToken = default);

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
