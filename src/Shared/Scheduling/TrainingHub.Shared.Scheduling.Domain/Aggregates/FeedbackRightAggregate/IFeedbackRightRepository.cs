using TrainingHub.Shared.Scheduling.Domain.Aggregates.RemovedAnswerAggregate;

namespace TrainingHub.Shared.Scheduling.Domain.Aggregates.FeedbackRightAggregate;

/// <summary>
/// Reads and stages what is stored about the right of the warned members to answer surveys.
/// </summary>
/// <remarks>Staging only; the use case commits through <see cref="ISchedulingUnitOfWork"/>.</remarks>
public interface IFeedbackRightRepository
{
    /// <summary>Finds what is stored about a member.</summary>
    /// <param name="member">The member.</param>
    /// <param name="cancellationToken">A token to cancel the read.</param>
    /// <returns>Their right to answer, or <see langword="null"/> when nothing counts against them.</returns>
    Task<FeedbackRight?> GetByMemberAsync(UserId member, CancellationToken cancellationToken = default);

    /// <summary>
    /// Finds what is stored about whoever wrote a removed answer, without telling the caller who that is.
    /// </summary>
    /// <param name="removedAnswer">The removed answer.</param>
    /// <param name="cancellationToken">A token to cancel the read.</param>
    /// <returns>Their right to answer, or <see langword="null"/> when nothing counted against them yet.</returns>
    Task<FeedbackRight?> GetByAuthorOfAsync(RemovedAnswer removedAnswer, CancellationToken cancellationToken = default);

    /// <summary>Stages the right of a member warned for the first time.</summary>
    /// <param name="feedbackRight">The right to answer.</param>
    void Add(FeedbackRight feedbackRight);

    /// <summary>Stages a change, under the version read.</summary>
    /// <param name="feedbackRight">The right to answer.</param>
    void Update(FeedbackRight feedbackRight);

    /// <summary>Stages a deletion, once nothing counts against the member or with their account.</summary>
    /// <param name="feedbackRight">The right to answer.</param>
    void Delete(FeedbackRight feedbackRight);
}
