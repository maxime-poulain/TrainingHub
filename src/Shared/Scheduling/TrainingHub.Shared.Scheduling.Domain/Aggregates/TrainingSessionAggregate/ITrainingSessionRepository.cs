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
    /// discarded session does not exist. A canceled session is not found either: nobody enrolls in
    /// it or withdraws from it (ADR 0127).
    /// </remarks>
    /// <param name="id">The identifier of the session.</param>
    /// <param name="cancellationToken">A token to cancel the read.</param>
    /// <returns>The published session, or <see langword="null"/>.</returns>
    Task<TrainingSession?> GetPublishedAsync(TrainingSessionId id, CancellationToken cancellationToken = default);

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
}
