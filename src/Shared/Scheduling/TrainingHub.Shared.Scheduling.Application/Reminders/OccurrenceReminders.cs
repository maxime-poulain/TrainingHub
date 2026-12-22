using TrainingHub.Shared.Application.IntegrationEvents;
using TrainingHub.Shared.Scheduling.Domain;

namespace TrainingHub.Shared.Scheduling.Application.Reminders;

/// <summary>
/// The batch that settles the reminders owed for the occurrences about to start: one per confirmed
/// enrollment and occurrence, staged in Scheduling's outbox (ADR 0140).
/// </summary>
/// <remarks>
/// <para>
/// Written once for both stacks, like the settlement of ADR 0121, and called by a worker each host
/// runs. It reads the clock once, asks the ledger what is owed, and for each reminder records a
/// line and stages a fact, all committed by one save: a reminder is staged if and only if its line
/// is written, and the line's key refuses a second one. The outbox then delivers each fact with
/// its retries, across restarts (ADR 0025, ADR 0034).
/// </para>
/// <para>
/// A member who took their seat inside the lead time is owed no reminder: their confirmation,
/// sent that minute, already says when and how to get in. The line is recorded all the same, as
/// waived, so the reminder does not come back at every poll. An occurrence moved since the seat
/// was taken is another matter: the confirmation announced a start that no longer holds, so its
/// holder is reminded however close the new start is.
/// </para>
/// </remarks>
public sealed class OccurrenceReminders(
    IOccurrenceReminderLedger ledger,
    IIntegrationEventPublisher<ISchedulingUnitOfWork> publisher,
    ISchedulingUnitOfWork unitOfWork,
    TimeProvider timeProvider)
{
    /// <summary>
    /// Settles one batch of the reminders owed.
    /// </summary>
    /// <param name="leadTime">How long before an occurrence starts its reminder is owed.</param>
    /// <param name="batchSize">The most reminders to settle.</param>
    /// <param name="cancellationToken">A token to cancel the asynchronous operation.</param>
    /// <returns>How many reminders were settled; a full batch means more may be owed.</returns>
    public async Task<int> StageDueAsync(TimeSpan leadTime, int batchSize, CancellationToken cancellationToken = default)
    {
        ArgumentOutOfRangeException.ThrowIfLessThanOrEqual(leadTime, TimeSpan.Zero);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(batchSize);

        var now = timeProvider.GetUtcNow();
        var due = await ledger.GetDueAsync(now, now + leadTime, batchSize, cancellationToken);

        if (due.Count == 0)
        {
            return 0;
        }

        foreach (var reminder in due)
        {
            // Waived for whoever declined the occurrence (ADR 0196), and otherwise only when the confirmation announced this very start: the seat was taken
            // inside the lead time, and the occurrence has not moved since.
            var waived = reminder.Declined
                         || (reminder.EnrolledAt > reminder.StartsAt - leadTime
                             && !(reminder.MovedAt > reminder.EnrolledAt));

            ledger.Record(reminder, waived, now);

            if (!waived)
            {
                await publisher.PublishAsync(
                    new TrainingOccurrenceReminderDueIntegrationEvent(
                        reminder.EnrollmentId,
                        reminder.TrainingSessionId,
                        reminder.TrainingOccurrenceId,
                        reminder.TrainingId,
                        reminder.TrainerId,
                        reminder.ParticipantId,
                        reminder.StartsAt),
                    cancellationToken);
            }
        }

        await unitOfWork.SaveChangesAsync(cancellationToken);

        return due.Count;
    }
}
