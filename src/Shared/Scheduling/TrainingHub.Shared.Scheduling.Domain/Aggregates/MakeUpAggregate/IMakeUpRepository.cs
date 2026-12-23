using TrainingHub.Shared.Scheduling.Domain.Aggregates.EnrollmentAggregate;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.TrainingSessionAggregate;

namespace TrainingHub.Shared.Scheduling.Domain.Aggregates.MakeUpAggregate;

/// <summary>
/// Reads and stages make-ups.
/// </summary>
/// <remarks>
/// Staging only; the use case commits through <see cref="ISchedulingUnitOfWork"/>. Every read is a
/// named question (ADR 0028).
/// </remarks>
public interface IMakeUpRepository
{
    /// <summary>Finds a make-up, or <see langword="null"/> when there is none.</summary>
    /// <param name="id">The make-up.</param>
    /// <param name="cancellationToken">A token to cancel the read.</param>
    /// <returns>The make-up, or <see langword="null"/>.</returns>
    Task<MakeUp?> GetByIdAsync(MakeUpId id, CancellationToken cancellationToken = default);

    /// <summary>Finds everything asked for one absence, whatever became of it.</summary>
    /// <param name="enrollmentId">The enrollment marked absent.</param>
    /// <param name="missedOccurrenceId">The class it was marked absent from.</param>
    /// <param name="cancellationToken">A token to cancel the read.</param>
    /// <returns>The make-ups, oldest first.</returns>
    Task<IReadOnlyList<MakeUp>> GetByAbsenceAsync(
        EnrollmentId enrollmentId, TrainingOccurrenceId missedOccurrenceId, CancellationToken cancellationToken = default);

    /// <summary>Finds the make-ups of an enrollment that are still requested, proposed or booked.</summary>
    /// <param name="enrollmentId">The enrollment.</param>
    /// <param name="cancellationToken">A token to cancel the read.</param>
    /// <returns>The open make-ups.</returns>
    Task<IReadOnlyList<MakeUp>> GetOpenByEnrollmentAsync(EnrollmentId enrollmentId, CancellationToken cancellationToken = default);

    /// <summary>Finds the make-ups proposed or booked in a session.</summary>
    /// <param name="hostSessionId">The session that gives the classes.</param>
    /// <param name="cancellationToken">A token to cancel the read.</param>
    /// <returns>The make-ups.</returns>
    Task<IReadOnlyList<MakeUp>> GetByHostSessionAsync(TrainingSessionId hostSessionId, CancellationToken cancellationToken = default);

    /// <summary>Finds what one session holds for a participant until they answer.</summary>
    /// <param name="participant">The absent member.</param>
    /// <param name="hostSessionId">The session that gives the classes proposed.</param>
    /// <param name="cancellationToken">A token to cancel the read.</param>
    /// <returns>The proposals, those whose time to answer is over included.</returns>
    Task<IReadOnlyList<MakeUp>> GetProposedToAsync(
        UserId participant, TrainingSessionId hostSessionId, CancellationToken cancellationToken = default);

    /// <summary>Finds the sessions that hold a place nobody confirmed in time.</summary>
    /// <param name="now">The present instant: a proposal due at or before it has lapsed.</param>
    /// <param name="cancellationToken">A token to cancel the read.</param>
    /// <returns>The sessions, each once.</returns>
    Task<IReadOnlyList<TrainingSessionId>> GetHostsOfLapsedProposalsAsync(DateTimeOffset now, CancellationToken cancellationToken = default);

    /// <summary>Stages a new make-up.</summary>
    /// <param name="makeUp">The make-up.</param>
    void Add(MakeUp makeUp);

    /// <summary>Marks a make-up read in this scope as changed.</summary>
    /// <param name="makeUp">The make-up.</param>
    void Update(MakeUp makeUp);
}
