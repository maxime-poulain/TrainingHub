using TrainingHub.Shared.Common.Pagination;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.RoomClosureAggregate.ValueObjects;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.TrainingSessionAggregate.ValueObjects;

namespace TrainingHub.Shared.Scheduling.Domain.Aggregates.TrainingSessionAggregate;

/// <summary>
/// Reads and stages training sessions, each one whole: its occurrences and their history come and
/// go with it.
/// </summary>
/// <remarks>
/// The three writing methods only stage a change; nothing reaches the store until the use case
/// commits through <see cref="ISchedulingUnitOfWork"/>. Every read is a named question a use case
/// asks, never a criteria handed in from outside (ADR 0028): one by identifier for the use cases,
/// one for a published session a member enrolls in (ADR 0127),
/// the two the facts of another context ask — a training's sessions, and a trainer's (ADR 0118) —
/// and the sessions whose enrollment is due to be held to its minimum (ADR 0121).
/// </remarks>
public interface ITrainingSessionRepository
{
    /// <summary>Serialize reservations for this room, joining the caller's transaction when it holds a member lock.</summary>
    Task<ICommitmentLock> LockRoomAsync(RoomCode room, CancellationToken cancellationToken = default);

    /// <summary>Other published sessions using the room within the requested date range.</summary>
    Task<IReadOnlyList<OccurrenceSchedule>> GetRoomBookingsAsync(RoomCode room, TrainingSessionId exceptSession,
        DateTimeOffset from, DateTimeOffset until, CancellationToken cancellationToken = default);

    /// <summary>The closures in force for the room within the requested date range (ADR 0205).</summary>
    Task<IReadOnlyList<ClosurePeriod>> GetRoomClosuresAsync(RoomCode room,
        DateTimeOffset from, DateTimeOffset until, CancellationToken cancellationToken = default);

    /// <summary>Hold the member's calendar stable against competing commitments until the write commits.</summary>
    Task<ICommitmentLock> LockCommitmentsAsync(UserId member, CancellationToken cancellationToken = default);

    /// <summary>
    /// Other dated commitments with the venue of each effective seat or teaching assignment. The session
    /// set aside is the one being joined; a booking for one class, made elsewhere or in that very session,
    /// is always counted (ADR 0200).
    /// </summary>
    Task<IReadOnlyList<MemberAppointment>> GetAppointmentsAsync(
        UserId member, TrainerId? trainer, TrainingSessionId? exceptSession, CancellationToken cancellationToken = default);

    /// <summary>The member's confirmed attendance and assigned teaching in other published sessions.</summary>
    Task<IReadOnlyList<OccurrenceSchedule>> GetCommitmentsAsync(
        UserId member, TrainerId? trainer, TrainingSessionId exceptSession, CancellationToken cancellationToken = default);

    /// <summary>Published sessions with an unanswered invitation, an unanswered request for a class back or a future assignment for this trainer.</summary>
    Task<IReadOnlyList<TrainingSession>> GetReplacementDutiesAsync(
        TrainerId trainer, DateTimeOffset now, CancellationToken cancellationToken = default);

    /// <summary>
    /// Sessions with an unanswered invitation or request for a class back, a missed start, or a class an earlier
    /// version left awaiting cover while a colleague held it.
    /// </summary>
    Task<IReadOnlyList<TrainingSession>> GetWithDueReplacementsAsync(
        DateTimeOffset now, int count, CancellationToken cancellationToken = default);

    /// <summary>
    /// Finds a session by identifier, with its occurrences, or <see langword="null"/> when there
    /// is none.
    /// </summary>
    /// <param name="id">The identifier of the session.</param>
    /// <param name="cancellationToken">A token to cancel the read.</param>
    /// <returns>The session, or <see langword="null"/>.</returns>
    Task<TrainingSession?> GetByIdAsync(TrainingSessionId id, CancellationToken cancellationToken = default);

    /// <summary>
    /// Finds a session a member may hold a seat in — a published one — or <see langword="null"/>
    /// when there is none.
    /// </summary>
    /// <remarks>
    /// The enrollment's own question, beside the trainer's: a member addresses somebody else's
    /// session, which is not a trainer reading their own (ADR 0122), and to a member a draft or a
    /// discarded session does not exist. A canceled or a completed session is not found either:
    /// nobody enrolls in it (ADR 0127, ADR 0145).
    /// </remarks>
    /// <param name="id">The identifier of the session.</param>
    /// <param name="cancellationToken">A token to cancel the read.</param>
    /// <returns>The published session, or <see langword="null"/>.</returns>
    Task<TrainingSession?> GetPublishedAsync(TrainingSessionId id, CancellationToken cancellationToken = default);

    /// <summary>
    /// Finds the session an enrollment is for, whatever became of it since, or
    /// <see langword="null"/> once it is gone.
    /// </summary>
    /// <remarks>
    /// The participant's question, asked once their own enrollment was found: the enrollment, not
    /// the session, is what a member addresses, so somebody else's session is never reached through
    /// it (ADR 0122, ADR 0127). The session stays available after withdrawal, cancellation or
    /// completion. The session itself decides which changes are still possible (ADR 0165).
    /// </remarks>
    /// <param name="id">The identifier of the session the enrollment names.</param>
    /// <param name="cancellationToken">A token to cancel the read.</param>
    /// <returns>The session, or <see langword="null"/>.</returns>
    Task<TrainingSession?> GetEnrolledInAsync(TrainingSessionId id, CancellationToken cancellationToken = default);

    /// <summary>
    /// Finds a canceled session, or <see langword="null"/> when there is none.
    /// </summary>
    /// <remarks>
    /// The question of the reaction that ends a canceled session's enrollments (ADR 0135), which
    /// addresses the session named by its cancellation, not one a trainer asked for (ADR 0122). It
    /// is asked inside the save that canceled the session, before the row says so, which is why
    /// the status is read on the session this unit of work holds rather than in the query.
    /// </remarks>
    /// <param name="id">The identifier of the session.</param>
    /// <param name="cancellationToken">A token to cancel the read.</param>
    /// <returns>The canceled session, or <see langword="null"/>.</returns>
    Task<TrainingSession?> GetCanceledAsync(TrainingSessionId id, CancellationToken cancellationToken = default);

    /// <summary>
    /// Finds published sessions with an overdue occurrence that has no attendance sheet.
    /// </summary>
    /// <remarks>
    /// Asked by the worker that presumes an occurrence nobody attested (ADR 0145). A session leaves the set
    /// once a sheet is opened for each of those occurrences, so a batch never comes back.
    /// </remarks>
    /// <param name="endedBefore">Only occurrences that ended at or before this instant.</param>
    /// <param name="count">How many sessions at most.</param>
    /// <param name="cancellationToken">A token to cancel the read.</param>
    /// <returns>The matching sessions, oldest creation first.</returns>
    Task<IReadOnlyList<TrainingSession>> GetWithOverdueOccurrencesWithoutSheetsAsync(
        DateTimeOffset endedBefore,
        int count,
        CancellationToken cancellationToken = default);

    /// <summary>
    /// Finds published sessions with an outcome for every occurrence.
    /// </summary>
    /// <remarks>
    /// Asked by the worker that completes sessions (ADR 0145). The session decides whether it is
    /// completed; the question only narrows the sessions it is asked of, and a session leaves the
    /// set once it is completed.
    /// </remarks>
    /// <param name="count">How many sessions at most.</param>
    /// <param name="cancellationToken">A token to cancel the read.</param>
    /// <returns>The matching sessions, oldest creation first.</returns>
    Task<IReadOnlyList<TrainingSession>> GetWithEveryOccurrenceSettledAsync(int count, CancellationToken cancellationToken = default);

    /// <summary>
    /// Finds every session of a training, whoever its trainer, with their occurrences.
    /// </summary>
    /// <param name="trainingId">The training.</param>
    /// <param name="cancellationToken">A token to cancel the read.</param>
    /// <returns>The sessions, in no particular order; none when the training has none.</returns>
    Task<IReadOnlyList<TrainingSession>> GetByTrainingIdAsync(TrainingId trainingId, CancellationToken cancellationToken = default);

    /// <summary>
    /// Finds every session of a trainer, whatever its training, with their occurrences.
    /// </summary>
    /// <param name="trainerId">The trainer.</param>
    /// <param name="cancellationToken">A token to cancel the read.</param>
    /// <returns>The sessions, in no particular order; none when the trainer has none.</returns>
    Task<IReadOnlyList<TrainingSession>> GetByTrainerIdAsync(TrainerId trainerId, CancellationToken cancellationToken = default);

    /// <summary>
    /// Reads one page of the sessions a trainer gives of one of their trainings, whatever their
    /// status, with their occurrences.
    /// </summary>
    /// <remarks>
    /// Both identifiers are criteria, so a training that is somebody else's answers an empty page:
    /// the caller's sessions of it, which are none (ADR 0122).
    /// </remarks>
    /// <param name="trainingId">The training.</param>
    /// <param name="trainerId">The trainer whose sessions to read.</param>
    /// <param name="paging">The page asked for.</param>
    /// <param name="cancellationToken">A token to cancel the read.</param>
    /// <returns>The page, newest first (ADR 0001).</returns>
    Task<PagedResult<TrainingSession>> GetPageByTrainingAndTrainerAsync(
        TrainingId trainingId,
        TrainerId trainerId,
        PageRequest paging,
        CancellationToken cancellationToken = default);

    /// <summary>
    /// Finds the sessions some enrollments are for, whatever has become of them, with their
    /// occurrences, so their participants can read what they enrolled in (ADR 0128).
    /// </summary>
    /// <remarks>
    /// A read for the participant, never a way to change a session: what a trainer changes is found
    /// through the ownership guard (ADR 0122).
    /// </remarks>
    /// <param name="ids">The sessions.</param>
    /// <param name="cancellationToken">A token to cancel the read.</param>
    /// <returns>The sessions found, in no particular order.</returns>
    Task<IReadOnlyList<TrainingSession>> GetForEnrollmentsAsync(
        IReadOnlyCollection<TrainingSessionId> ids,
        CancellationToken cancellationToken = default);

    /// <summary>
    /// Reads one page of the sessions of a training that anybody may still enroll in, or soon will:
    /// published, open to newcomers, their enrollment not closed yet (ADR 0128).
    /// </summary>
    /// <param name="trainingId">The training.</param>
    /// <param name="now">The present instant: an enrollment that closed at or before it is over.</param>
    /// <param name="paging">The page asked for.</param>
    /// <param name="cancellationToken">A token to cancel the read.</param>
    /// <returns>The page, the enrollment closing soonest first, with their occurrences.</returns>
    Task<PagedResult<TrainingSession>> GetOfferedPageByTrainingAsync(
        TrainingId trainingId,
        DateTimeOffset now,
        PageRequest paging,
        CancellationToken cancellationToken = default);

    /// <summary>
    /// Finds published sessions whose enrollment has closed and that were not yet held to their
    /// minimum, the earliest closed first, with their occurrences (ADR 0121).
    /// </summary>
    /// <param name="now">The present instant: an enrollment closed at or before it is due.</param>
    /// <param name="count">How many sessions to answer at most.</param>
    /// <param name="cancellationToken">A token to cancel the read.</param>
    /// <returns>Up to <paramref name="count"/> sessions; none when nothing is due.</returns>
    Task<IReadOnlyList<TrainingSession>> GetDueForEnrollmentSettlementAsync(
        DateTimeOffset now,
        int count,
        CancellationToken cancellationToken = default);

    /// <summary>
    /// Stages a new session to be written when the unit of work commits.
    /// </summary>
    /// <param name="trainingSession">The session.</param>
    void Add(TrainingSession trainingSession);

    /// <summary>
    /// Stages the changes made to a session that was read through this repository.
    /// </summary>
    /// <param name="trainingSession">The session.</param>
    void Update(TrainingSession trainingSession);

    /// <summary>
    /// Stages the removal of a session, its occurrences included.
    /// </summary>
    /// <param name="trainingSession">The session.</param>
    void Delete(TrainingSession trainingSession);

    /// <summary>
    /// Finds the sessions whose waiting list is behind the clock: an offer nobody answered, a session that began and
    /// whose requests now only give a priority elsewhere, or a request whose priority has ended, that of a session
    /// nobody gave a new date included (ADR 0213).
    /// </summary>
    /// <remarks>A session leaves this set once its list is brought up to date, so a full batch always advances.</remarks>
    Task<IReadOnlyList<TrainingSession>> GetWithExpiredOffersAsync(
        DateTimeOffset now, int count, CancellationToken cancellationToken = default);

    /// <summary>Finds an erased account's waiting entries, including outstanding offers.</summary>
    Task<IReadOnlyList<TrainingSession>> GetWaitingByMemberAsync(
        UserId member, CancellationToken cancellationToken = default);

    /// <summary>
    /// Finds the session one member waits for, or waited for, whatever became of it: a request that outlived its
    /// session can still be left (ADR 0213).
    /// </summary>
    Task<TrainingSession?> GetWaitedForAsync(
        TrainingSessionId id, UserId member, CancellationToken cancellationToken = default);

    /// <summary>
    /// Finds the published sessions in the days before they open to everybody, while a member still has the least time
    /// to answer and somebody who waited for another session of the training has a priority to use. The earliest
    /// opening comes first (ADR 0213).
    /// </summary>
    Task<IReadOnlyList<TrainingSessionId>> GetOpeningToWaitingMembersAsync(
        DateTimeOffset now, CancellationToken cancellationToken = default);

    /// <summary>
    /// Finds the other sessions of the same training that members wait for, or waited for, or that hold a seat
    /// for one of them.
    /// </summary>
    /// <param name="id">The session left out.</param>
    /// <param name="member">The only member asked about, or <see langword="null"/> for everybody.</param>
    /// <param name="cancellationToken">A token to cancel the read.</param>
    Task<IReadOnlyList<TrainingSession>> GetOthersWaitedForAsync(
        TrainingSessionId id, UserId? member, CancellationToken cancellationToken = default);
}
