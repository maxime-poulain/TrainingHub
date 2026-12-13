namespace TrainingHub.Shared.Scheduling.Domain.Aggregates.TrainingSessionAggregate;

/// <summary>
/// Reads and stages training sessions, each one whole: its occurrences and their history come and
/// go with it.
/// </summary>
/// <remarks>
/// The three writing methods only stage a change; nothing reaches the store until the use case
/// commits through <see cref="ISchedulingUnitOfWork"/>. Every read is a named question a use case
/// asks, never a criteria handed in from outside (ADR 0028), which is why there is one today: no
/// use case asks another yet.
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
