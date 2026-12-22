namespace TrainingHub.Shared.Scheduling.Application.Queries;

/// <summary>
/// Whether a class still waits for a new date, read when somebody is about to be written to
/// (ADR 0197).
/// </summary>
public interface IPendingDateQuery
{
    /// <summary>
    /// Whether that postponement still holds: the session is published, and the class has had no
    /// date since. A class postponed again later is another postponement, followed up on its own.
    /// </summary>
    /// <param name="trainingSessionId">The session.</param>
    /// <param name="trainingOccurrenceId">The class.</param>
    /// <param name="postponedAt">When it was postponed.</param>
    /// <param name="cancellationToken">A token to cancel the asynchronous operation.</param>
    /// <returns>Whether a new date is still expected.</returns>
    Task<bool> IsPendingAsync(
        Guid trainingSessionId, Guid trainingOccurrenceId, DateTimeOffset postponedAt, CancellationToken cancellationToken = default);
}
