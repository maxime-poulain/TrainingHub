using TrainingHub.Shared.Scheduling.Domain.Aggregates.EnrollmentAggregate;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.FeedbackAnswerAggregate;

namespace TrainingHub.Shared.Scheduling.Domain.Aggregates.RemovedAnswerAggregate;

/// <summary>
/// Reads and stages the answers the administration removed.
/// </summary>
/// <remarks>Staging only; the use case commits through <see cref="ISchedulingUnitOfWork"/>.</remarks>
public interface IRemovedAnswerRepository
{
    /// <summary>Finds a removed answer.</summary>
    /// <param name="id">The removed answer.</param>
    /// <param name="cancellationToken">A token to cancel the read.</param>
    /// <returns>The removed answer, or <see langword="null"/>.</returns>
    Task<RemovedAnswer?> GetByIdAsync(RemovedAnswerId id, CancellationToken cancellationToken = default);

    /// <summary>Reads the removed answers of a member, which are their warnings.</summary>
    /// <param name="member">The member.</param>
    /// <param name="cancellationToken">A token to cancel the read.</param>
    /// <returns>The removed answers.</returns>
    Task<IReadOnlyList<RemovedAnswer>> GetByMemberAsync(UserId member, CancellationToken cancellationToken = default);

    /// <summary>
    /// Reads the removed answers of whoever gave an answer, without telling the caller who that is.
    /// </summary>
    /// <param name="answer">The answer.</param>
    /// <param name="cancellationToken">A token to cancel the read.</param>
    /// <returns>The removed answers. None once retention forgot the author.</returns>
    Task<IReadOnlyList<RemovedAnswer>> GetByAuthorOfAsync(FeedbackAnswer answer, CancellationToken cancellationToken = default);

    /// <summary>Reads the removed answers some enrollments gave.</summary>
    /// <param name="enrollmentIds">The enrollments.</param>
    /// <param name="cancellationToken">A token to cancel the read.</param>
    /// <returns>The removed answers.</returns>
    Task<IReadOnlyList<RemovedAnswer>> GetByEnrollmentsAsync(
        IReadOnlyCollection<EnrollmentId> enrollmentIds, CancellationToken cancellationToken = default);

    /// <summary>Stages a removed answer.</summary>
    /// <param name="removedAnswer">The removed answer.</param>
    void Add(RemovedAnswer removedAnswer);

    /// <summary>Marks a removed answer read in this scope as changed.</summary>
    /// <param name="removedAnswer">The removed answer.</param>
    void Update(RemovedAnswer removedAnswer);

    /// <summary>Stages the deletion of a removed answer, with the account it names.</summary>
    /// <param name="removedAnswer">The removed answer.</param>
    void Delete(RemovedAnswer removedAnswer);
}
