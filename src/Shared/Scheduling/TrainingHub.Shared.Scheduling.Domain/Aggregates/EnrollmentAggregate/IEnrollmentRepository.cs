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
    /// Finds the enrollments that attend one class of another session, named by its sheet (ADR 0200).
    /// </summary>
    /// <param name="ids">The enrollments.</param>
    /// <param name="cancellationToken">A token to cancel the read.</param>
    /// <returns>Those that exist.</returns>
    Task<IReadOnlyList<Enrollment>> GetGuestsAsync(IReadOnlyCollection<EnrollmentId> ids, CancellationToken cancellationToken = default);

    /// <summary>
    /// Finds every confirmed enrollment of a member, including those in finished sessions.
    /// </summary>
    /// <param name="participant">The member.</param>
    /// <param name="cancellationToken">A token to cancel the read.</param>
    /// <returns>The confirmed enrollments, in no particular order.</returns>
    Task<IReadOnlyList<Enrollment>> GetConfirmedByParticipantAsync(UserId participant, CancellationToken cancellationToken = default);

    /// <summary>
    /// Reads one page of a member's enrollments, newest first, whatever became of them.
    /// </summary>
    /// <param name="participant">The member.</param>
    /// <param name="paging">The page asked for.</param>
    /// <param name="now">The instant at which to check retention.</param>
    /// <param name="cancellationToken">A token to cancel the read.</param>
    /// <returns>The page.</returns>
    Task<PagedResult<Enrollment>> GetPageByParticipantAsync(
        UserId participant,
        PageRequest paging,
        DateTimeOffset now,
        CancellationToken cancellationToken = default);

    /// <summary>Page through one participant's confirmed or excluded seats in published sessions still underway or upcoming.</summary>
    Task<PagedResult<Enrollment>> GetDisciplinePageByParticipantAsync(
        UserId participant, PageRequest paging, DateTimeOffset now, CancellationToken cancellationToken = default);

    /// <summary>
    /// Finds every confirmed enrollment of a session.
    /// </summary>
    /// <remarks>
    /// Asked when the session is canceled, to end each of them with it (ADR 0135).
    /// </remarks>
    /// <param name="trainingSessionId">The session.</param>
    /// <param name="cancellationToken">A token to cancel the read.</param>
    /// <returns>The confirmed enrollments, in no particular order.</returns>
    Task<IReadOnlyList<Enrollment>> GetConfirmedBySessionAsync(
        TrainingSessionId trainingSessionId,
        CancellationToken cancellationToken = default);

    /// <summary>
    /// Finds the confirmed enrollments of a session whose participant shares practical needs.
    /// </summary>
    /// <param name="trainingSessionId">The session.</param>
    /// <param name="cancellationToken">A token to cancel the read.</param>
    /// <returns>Those enrollments, in no particular order.</returns>
    Task<IReadOnlyList<Enrollment>> GetWithAccommodationsBySessionAsync(
        TrainingSessionId trainingSessionId,
        CancellationToken cancellationToken = default);

    /// <summary>
    /// Finds every enrollment that could have held a seat when an occurrence began, including
    /// those ended by cancellation, exclusion or a participant leaving after teaching began.
    /// </summary>
    /// <remarks>
    /// Asked to open an attendance sheet, which lists who held a seat for the occurrence (ADR 0145).
    /// </remarks>
    /// <param name="trainingSessionId">The session.</param>
    /// <param name="cancellationToken">A token to cancel the read.</param>
    /// <returns>The enrollments, in no particular order.</returns>
    Task<IReadOnlyList<Enrollment>> GetParticipantsBySessionAsync(
        TrainingSessionId trainingSessionId,
        CancellationToken cancellationToken = default);

    /// <summary>
    /// Reads one page of a session's participants: the enrollments that hold a seat, or held one
    /// when the session was canceled (ADR 0135).
    /// </summary>
    /// <param name="trainingSessionId">The session.</param>
    /// <param name="paging">The page asked for.</param>
    /// <param name="now">The instant at which to check retention.</param>
    /// <param name="cancellationToken">A token to cancel the read.</param>
    /// <returns>The page, newest first, as every page of an aggregate is (ADR 0001).</returns>
    Task<PagedResult<Enrollment>> GetParticipantPageBySessionAsync(
        TrainingSessionId trainingSessionId,
        PageRequest paging,
        DateTimeOffset now,
        CancellationToken cancellationToken = default);

    /// <summary>
    /// Whether a member already holds a seat in a session.
    /// </summary>
    /// <remarks>
    /// The fact behind one confirmed enrollment per member and session. Asked before a seat is taken,
    /// and backed by a unique index over the confirmed ones, which settles two requests racing past
    /// it (ADR 0127).
    /// </remarks>
    /// <param name="trainingSessionId">The session.</param>
    /// <param name="participant">The member.</param>
    /// <param name="cancellationToken">A token to cancel the read.</param>
    /// <returns><see langword="true"/> when a confirmed enrollment exists.</returns>
    Task<bool> HoldsASeatAsync(TrainingSessionId trainingSessionId, UserId participant, CancellationToken cancellationToken = default);

    /// <summary>Whether this trainer refused the member in this session, even if the reason expired.</summary>
    Task<bool> WasRefusedAsync(TrainingSessionId trainingSessionId, UserId participant, CancellationToken cancellationToken = default);

    /// <summary>
    /// Whether a member already has a make-up place in one class, for whichever absence: confirmed, or proposed
    /// and still theirs to confirm.
    /// </summary>
    /// <remarks>
    /// Asked before a class is proposed (ADR 0211). Two proposals of one class at the same moment meet on the row
    /// version of its session, which both write.
    /// </remarks>
    /// <param name="occurrenceId">The class.</param>
    /// <param name="participant">The member.</param>
    /// <param name="now">The present instant, from which a proposal nobody answered in time holds nothing.</param>
    /// <param name="cancellationToken">A token to cancel the read.</param>
    /// <returns><see langword="true"/> when one of their make-ups names that class.</returns>
    Task<bool> HoldsAMakeUpPlaceAsync(
        TrainingOccurrenceId occurrenceId, UserId participant, DateTimeOffset now, CancellationToken cancellationToken = default);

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

    /// <summary>
    /// Asked by a withdrawal whose save was refused: whether the only thing recorded since the enrollment
    /// was read is that its participant was asked to confirm their attendance.
    /// </summary>
    /// <remarks>
    /// When it is, the enrollment takes that invitation over with its decision untouched, and the same
    /// withdrawal may be saved once more. Whatever else changed, whatever it is, answers no and changes
    /// nothing. This is the withdrawal's alone: the invitation has no say in whether a participant may
    /// leave, and no other operation may be saved again after losing a race (ADR 0164, ADR 0209).
    /// </remarks>
    /// <param name="enrollment">The withdrawn enrollment, read in this scope.</param>
    /// <param name="cancellationToken">A token to cancel the read.</param>
    /// <returns><see langword="true"/> when the invitation alone was recorded meanwhile.</returns>
    Task<bool> AcceptConcurrentInvitationAsync(Enrollment enrollment, CancellationToken cancellationToken = default);

    /// <summary>Counts all confirmed enrollments by their reply to this revision.</summary>
    Task<(int Reconfirmed, int Pending)> CountRepliesAsync(
        TrainingSessionId sessionId, FirstScheduleId scheduleId, CancellationToken cancellationToken);
}
