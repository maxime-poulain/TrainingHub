using TrainingHub.Shared.Common.Pagination;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.TrainingSessionAggregate;

namespace TrainingHub.Shared.Scheduling.Domain.Aggregates.EnrollmentAggregate;

/// <summary>
/// Reads and stages enrollments.
/// </summary>
/// <remarks>
/// Staging only; the use case commits through <see cref="ISchedulingUnitOfWork"/>, together with
/// the session whose seats changed. Every read is a named question (ADR 0028).
/// </remarks>
public interface IEnrollmentRepository
{
    /// <summary>
    /// Finds an enrollment by identifier, or <see langword="null"/> when there is none.
    /// </summary>
    /// <param name="id">The enrollment.</param>
    /// <param name="cancellationToken">A token to cancel the read.</param>
    /// <returns>The enrollment, or <see langword="null"/>.</returns>
    Task<Enrollment?> GetByIdAsync(EnrollmentId id, CancellationToken cancellationToken = default);

    /// <summary>
    /// Finds every enrollment of a member that still holds a seat, whatever its session.
    /// </summary>
    /// <param name="participant">The member.</param>
    /// <param name="cancellationToken">A token to cancel the read.</param>
    /// <returns>The active enrollments, in no particular order.</returns>
    Task<IReadOnlyList<Enrollment>> GetActiveByParticipantAsync(UserId participant, CancellationToken cancellationToken = default);

    /// <summary>
    /// Reads one page of a member's enrollments, newest first, whatever became of them.
    /// </summary>
    /// <param name="participant">The member.</param>
    /// <param name="paging">The page asked for.</param>
    /// <param name="cancellationToken">A token to cancel the read.</param>
    /// <returns>The page.</returns>
    Task<PagedResult<Enrollment>> GetPageByParticipantAsync(
        UserId participant,
        PageRequest paging,
        CancellationToken cancellationToken = default);

    /// <summary>
    /// Reads one page of the enrollments of a session that still hold a seat: its participants.
    /// </summary>
    /// <param name="trainingSessionId">The session.</param>
    /// <param name="paging">The page asked for.</param>
    /// <param name="cancellationToken">A token to cancel the read.</param>
    /// <returns>The page, newest first, as every page of an aggregate is (ADR 0001).</returns>
    Task<PagedResult<Enrollment>> GetActivePageBySessionAsync(
        TrainingSessionId trainingSessionId,
        PageRequest paging,
        CancellationToken cancellationToken = default);

    /// <summary>
    /// Whether a member already holds a seat in a session.
    /// </summary>
    /// <remarks>
    /// The fact behind one active enrollment per member and session. Asked before a seat is taken,
    /// and backed by a unique index over the active ones, which settles two requests racing past
    /// it (ADR 0127).
    /// </remarks>
    /// <param name="trainingSessionId">The session.</param>
    /// <param name="participant">The member.</param>
    /// <param name="cancellationToken">A token to cancel the read.</param>
    /// <returns><see langword="true"/> when an active enrollment exists.</returns>
    Task<bool> HoldsASeatAsync(TrainingSessionId trainingSessionId, UserId participant, CancellationToken cancellationToken = default);

    /// <summary>
    /// Stages a new enrollment.
    /// </summary>
    /// <param name="enrollment">The enrollment.</param>
    void Add(Enrollment enrollment);

    /// <summary>
    /// Marks an enrollment read in this scope as changed.
    /// </summary>
    /// <param name="enrollment">The enrollment.</param>
    void Update(Enrollment enrollment);
}
