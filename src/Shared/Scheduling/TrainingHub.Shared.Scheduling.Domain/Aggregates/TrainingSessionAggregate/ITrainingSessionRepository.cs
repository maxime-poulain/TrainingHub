namespace TrainingHub.Shared.Scheduling.Domain.Aggregates.TrainingSessionAggregate;

/// <summary>
/// Reads and stages training sessions, each one whole: its occurrences and their history come and
/// go with it.
/// </summary>
/// <remarks>
/// The three writing methods only stage a change; nothing reaches the store until the use case
/// commits through <see cref="ISchedulingUnitOfWork"/>. Every read is a named question a use case
/// asks, never a criteria handed in from outside (ADR 0028): one by identifier for the use cases,
/// and the two the facts of another context ask — a training's sessions, and a trainer's
/// (ADR 0118).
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
    /// Finds every session of a training, whoever its trainer, with their occurrences.
    /// </summary>
    /// <param name="trainingId">The training.</param>
    /// <param name="cancellationToken">A token to cancel the read.</param>
    /// <returns>The sessions, in no particular order; none when the training has none.</returns>
    Task<IReadOnlyList<TrainingSession>> GetByTrainingIdAsync(TrainingId trainingId, CancellationToken cancellationToken = default);

    /// <summary>
    /// Finds every session of a trainer, whatever its training, with their occurrences.
    /// </summary>
    /// <param name="trainerId">The account of the trainer.</param>
    /// <param name="cancellationToken">A token to cancel the read.</param>
    /// <returns>The sessions, in no particular order; none when the trainer has none.</returns>
    Task<IReadOnlyList<TrainingSession>> GetByTrainerIdAsync(UserId trainerId, CancellationToken cancellationToken = default);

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
