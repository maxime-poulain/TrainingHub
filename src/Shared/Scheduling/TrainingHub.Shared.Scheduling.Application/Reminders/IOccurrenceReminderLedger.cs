namespace TrainingHub.Shared.Scheduling.Application.Reminders;

/// <summary>
/// The record of every reminder already settled, one line per enrollment, occurrence and start,
/// and the question of which ones are still owed (ADR 0140).
/// </summary>
/// <remarks>
/// A reminder is bookkeeping about a delivery, not a rule of the session, so it is held beside the
/// aggregates rather than in one. A line is written by the save that stages its fact, through
/// Scheduling's unit of work, and its key refuses a second line for the same reminder: that is what
/// keeps two hosts, or two polls, from staging one reminder twice.
/// </remarks>
public interface IOccurrenceReminderLedger
{
    /// <summary>
    /// Answers the reminders the ledger does not hold yet, earliest start first: the confirmed
    /// enrollments of published sessions, for each occurrence that starts after
    /// <paramref name="now"/> and no later than <paramref name="until"/>.
    /// </summary>
    /// <param name="now">The present instant: an occurrence already started is owed nothing.</param>
    /// <param name="until">The end of the window, the present instant plus the lead time.</param>
    /// <param name="count">The most reminders to answer.</param>
    /// <param name="cancellationToken">A token to cancel the asynchronous operation.</param>
    /// <returns>The reminders still to settle, at most <paramref name="count"/>.</returns>
    Task<IReadOnlyList<DueOccurrenceReminder>> GetDueAsync(
        DateTimeOffset now,
        DateTimeOffset until,
        int count,
        CancellationToken cancellationToken = default);

    /// <summary>
    /// Registers a reminder as settled, to be written when the unit of work commits.
    /// </summary>
    /// <param name="reminder">The reminder settled.</param>
    /// <param name="waived">Whether it was settled by sending nothing.</param>
    /// <param name="now">The present instant.</param>
    void Record(DueOccurrenceReminder reminder, bool waived, DateTimeOffset now);
}
