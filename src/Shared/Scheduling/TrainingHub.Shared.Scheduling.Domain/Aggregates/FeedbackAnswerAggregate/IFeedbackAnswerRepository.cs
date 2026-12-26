using TrainingHub.Shared.Scheduling.Domain.Aggregates.EnrollmentAggregate;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.TrainingSessionAggregate;

namespace TrainingHub.Shared.Scheduling.Domain.Aggregates.FeedbackAnswerAggregate;

/// <summary>
/// Reads and stages the answers to feedback surveys.
/// </summary>
/// <remarks>
/// Staging only; the use case commits through <see cref="ISchedulingUnitOfWork"/>. Whose answer it is belongs
/// in the question, so that no caller ever reads the author (ADR 0220).
/// </remarks>
public interface IFeedbackAnswerRepository
{
    /// <summary>
    /// Finds the answer an account gave from one of its enrollments. An answer of somebody else's is not found.
    /// </summary>
    /// <param name="enrollmentId">The enrollment.</param>
    /// <param name="author">The account that asks.</param>
    /// <param name="cancellationToken">A token to cancel the read.</param>
    /// <returns>The answer, or <see langword="null"/>.</returns>
    Task<FeedbackAnswer?> GetOwnAsync(EnrollmentId enrollmentId, UserId author, CancellationToken cancellationToken = default);

    /// <summary>
    /// Reads every answer of an account, for its erasure.
    /// </summary>
    /// <param name="author">The account.</param>
    /// <param name="cancellationToken">A token to cancel the read.</param>
    /// <returns>The answers.</returns>
    Task<IReadOnlyList<FeedbackAnswer>> GetByAuthorAsync(UserId author, CancellationToken cancellationToken = default);

    /// <summary>
    /// Reads the answers some enrollments gave.
    /// </summary>
    /// <param name="enrollmentIds">The enrollments.</param>
    /// <param name="cancellationToken">A token to cancel the read.</param>
    /// <returns>The answers. An enrollment that gave none has none here.</returns>
    Task<IReadOnlyList<FeedbackAnswer>> GetByEnrollmentsAsync(
        IReadOnlyCollection<EnrollmentId> enrollmentIds, CancellationToken cancellationToken = default);

    /// <summary>
    /// Reads the answers about some sessions, to compute averages. Nothing read here is changed.
    /// </summary>
    /// <param name="trainingSessionIds">The sessions.</param>
    /// <param name="cancellationToken">A token to cancel the read.</param>
    /// <returns>The answers.</returns>
    Task<IReadOnlyList<FeedbackAnswer>> GetBySessionsAsync(
        IReadOnlyCollection<TrainingSessionId> trainingSessionIds, CancellationToken cancellationToken = default);

    /// <summary>
    /// Stages a new answer.
    /// </summary>
    /// <param name="feedbackAnswer">The answer.</param>
    void Add(FeedbackAnswer feedbackAnswer);

    /// <summary>
    /// Marks an answer read in this scope as changed.
    /// </summary>
    /// <param name="feedbackAnswer">The answer.</param>
    void Update(FeedbackAnswer feedbackAnswer);

    /// <summary>
    /// Stages the deletion of an answer, its stars and comments included.
    /// </summary>
    /// <param name="feedbackAnswer">The answer.</param>
    void Delete(FeedbackAnswer feedbackAnswer);
}
