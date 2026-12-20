using TrainingHub.Shared.Scheduling.Domain.Aggregates.TrainingSessionAggregate;

namespace TrainingHub.Shared.Scheduling.Domain.Aggregates.AttendanceSheetAggregate;

/// <summary>
/// Reads and stages attendance sheets.
/// </summary>
/// <remarks>
/// Staging only; the use case commits through <see cref="ISchedulingUnitOfWork"/>. Every read is a
/// named question (ADR 0028).
/// </remarks>
public interface IAttendanceSheetRepository
{
    /// <summary>
    /// Finds the sheet of one occurrence, or <see langword="null"/> when none was opened.
    /// </summary>
    /// <param name="trainingOccurrenceId">The occurrence.</param>
    /// <param name="cancellationToken">A token to cancel the read.</param>
    /// <returns>The sheet, or <see langword="null"/>.</returns>
    Task<AttendanceSheet?> GetByOccurrenceAsync(TrainingOccurrenceId trainingOccurrenceId, CancellationToken cancellationToken = default);

    /// <summary>
    /// Finds every sheet of a session, in no particular order.
    /// </summary>
    /// <param name="trainingSessionId">The session.</param>
    /// <param name="cancellationToken">A token to cancel the read.</param>
    /// <returns>The sheets opened for the session's occurrences.</returns>
    Task<IReadOnlyList<AttendanceSheet>> GetBySessionAsync(TrainingSessionId trainingSessionId, CancellationToken cancellationToken = default);

    /// <summary>
    /// Finds, among the occurrences asked about, those that already have an outcome.
    /// </summary>
    /// <remarks>
    /// The fact a session needs to know whether it is completed (ADR 0145): the session decides.
    /// </remarks>
    /// <param name="trainingOccurrenceIds">The occurrences asked about.</param>
    /// <param name="cancellationToken">A token to cancel the read.</param>
    /// <returns>The occurrences with an outcome.</returns>
    Task<IReadOnlyCollection<TrainingOccurrenceId>> GetOccurrencesWithAnOutcomeAsync(
        IReadOnlyCollection<TrainingOccurrenceId> trainingOccurrenceIds,
        CancellationToken cancellationToken = default);

    /// <summary>
    /// Finds the sheets a trainer opened and left without an outcome whose occurrence ended before a given instant.
    /// </summary>
    /// <param name="endedBefore">Only occurrences that ended at or before this instant.</param>
    /// <param name="count">How many sheets at most.</param>
    /// <param name="cancellationToken">A token to cancel the read.</param>
    /// <returns>The open sheets, oldest occurrence first.</returns>
    Task<IReadOnlyList<AttendanceSheet>> GetWithoutOutcomeEndedBeforeAsync(
        DateTimeOffset endedBefore,
        int count,
        CancellationToken cancellationToken = default);

    /// <summary>
    /// Stages a new sheet.
    /// </summary>
    /// <param name="attendanceSheet">The sheet.</param>
    void Add(AttendanceSheet attendanceSheet);

    /// <summary>
    /// Marks a sheet read in this scope as changed.
    /// </summary>
    /// <param name="attendanceSheet">The sheet.</param>
    void Update(AttendanceSheet attendanceSheet);
}
