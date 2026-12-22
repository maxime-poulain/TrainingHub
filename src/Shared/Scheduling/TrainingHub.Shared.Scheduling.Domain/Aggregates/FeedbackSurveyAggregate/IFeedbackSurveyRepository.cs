using TrainingHub.Shared.Common.Pagination;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.TrainingSessionAggregate;

namespace TrainingHub.Shared.Scheduling.Domain.Aggregates.FeedbackSurveyAggregate;

/// <summary>
/// Reads and stages feedback surveys.
/// </summary>
/// <remarks>
/// Staging only; the use case commits through <see cref="ISchedulingUnitOfWork"/>. Every read is a
/// named question (ADR 0028).
/// </remarks>
public interface IFeedbackSurveyRepository
{
    /// <summary>
    /// Finds the survey of a session, or <see langword="null"/> when the session is not completed or
    /// was completed before surveys existed.
    /// </summary>
    /// <param name="trainingSessionId">The session.</param>
    /// <param name="cancellationToken">A token to cancel the read.</param>
    /// <returns>The survey, or <see langword="null"/>.</returns>
    Task<FeedbackSurvey?> GetBySessionAsync(TrainingSessionId trainingSessionId, CancellationToken cancellationToken = default);

    /// <summary>
    /// Reads one page of every survey, the latest to close first.
    /// </summary>
    /// <param name="paging">The page asked for.</param>
    /// <param name="cancellationToken">A token to cancel the read.</param>
    /// <returns>The page.</returns>
    Task<PagedResult<FeedbackSurvey>> GetPageAsync(PageRequest paging, CancellationToken cancellationToken = default);

    /// <summary>
    /// Stages a new survey.
    /// </summary>
    /// <param name="feedbackSurvey">The survey.</param>
    void Add(FeedbackSurvey feedbackSurvey);

    /// <summary>
    /// Marks a survey read in this scope as changed.
    /// </summary>
    /// <param name="feedbackSurvey">The survey.</param>
    void Update(FeedbackSurvey feedbackSurvey);
}
