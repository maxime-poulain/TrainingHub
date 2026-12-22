using TrainingHub.Shared.Application.IntegrationEvents;
using TrainingHub.Shared.Scheduling.Domain;

namespace TrainingHub.Shared.Scheduling.Application.Reminders;

/// <summary>
/// One message the follow-up ledger does not hold yet, about a class postponed without a new date
/// (ADR 0197).
/// </summary>
/// <param name="TrainingSessionId">The session the class belongs to.</param>
/// <param name="TrainingOccurrenceId">The class.</param>
/// <param name="TrainingId">The training the session delivers.</param>
/// <param name="TrainerId">The trainer responsible for the session.</param>
/// <param name="StartsAt">When the class was to start.</param>
/// <param name="PostponedAt">When it was postponed.</param>
/// <param name="Escalated">Whether it is the administration's turn, rather than the trainer's.</param>
public sealed record DuePendingDate(
    Guid TrainingSessionId,
    Guid TrainingOccurrenceId,
    Guid TrainingId,
    Guid TrainerId,
    DateTimeOffset StartsAt,
    DateTimeOffset PostponedAt,
    bool Escalated);

/// <summary>
/// The record of who was already asked about each postponement, and the question of who is still to
/// be asked (ADR 0197).
/// </summary>
/// <remarks>
/// Held beside the aggregates for the reason of the reminder ledger (ADR 0140): it says what was
/// sent, and no rule of the session depends on it.
/// </remarks>
public interface IPendingDateLedger
{
    /// <summary>
    /// Answers what is due, oldest postponement first: the trainer of a class postponed by
    /// <paramref name="postponedBy"/>, then the administration once that trainer was reminded by
    /// <paramref name="remindedBy"/>. Published sessions alone, while the class has no date.
    /// </summary>
    /// <param name="postponedBy">The latest postponement whose trainer is due a reminder.</param>
    /// <param name="remindedBy">The latest reminder after which the administration is told.</param>
    /// <param name="count">The most to answer.</param>
    /// <param name="cancellationToken">A token to cancel the asynchronous operation.</param>
    /// <returns>What is due, at most <paramref name="count"/>.</returns>
    Task<IReadOnlyList<DuePendingDate>> GetDueAsync(
        DateTimeOffset postponedBy, DateTimeOffset remindedBy, int count, CancellationToken cancellationToken = default);

    /// <summary>Registers one message as staged, to be written when the unit of work commits.</summary>
    /// <param name="pending">The message.</param>
    /// <param name="now">The present instant.</param>
    void Record(DuePendingDate pending, DateTimeOffset now);
}

/// <summary>
/// The batch that follows up on the classes postponed without a new date: their trainer after two
/// weeks, then the administration a week later (ADR 0197).
/// </summary>
/// <remarks>
/// Written once for both stacks and called by the reminder worker each host runs. It cancels
/// nothing and sets no date: whether the class is given stays a person's decision. The week of the
/// administration counts from the reminder, so a trainer always has it in full, even when a host
/// was down on the fourteenth day.
/// </remarks>
public sealed class PendingDates(
    IPendingDateLedger ledger,
    IIntegrationEventPublisher<ISchedulingUnitOfWork> publisher,
    ISchedulingUnitOfWork unitOfWork,
    TimeProvider timeProvider)
{
    /// <summary>How long a class waits for a new date before its trainer is reminded.</summary>
    public static readonly TimeSpan BeforeTheReminder = TimeSpan.FromDays(14);

    /// <summary>How long after that reminder the administration is told.</summary>
    public static readonly TimeSpan BeforeTheEscalation = TimeSpan.FromDays(7);

    /// <summary>Records and stages one batch, in one save.</summary>
    /// <param name="batchSize">The most messages to stage.</param>
    /// <param name="cancellationToken">A token to cancel the asynchronous operation.</param>
    /// <returns>How many were staged. A full batch means more may be due.</returns>
    public async Task<int> StageDueAsync(int batchSize, CancellationToken cancellationToken = default)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(batchSize);

        var now = timeProvider.GetUtcNow();
        var due = await ledger.GetDueAsync(now - BeforeTheReminder, now - BeforeTheEscalation, batchSize, cancellationToken);

        foreach (var item in due)
        {
            ledger.Record(item, now);
            await publisher.PublishAsync(
                item.Escalated
                    ? new NewDateEscalationDueIntegrationEvent(
                        item.TrainingSessionId, item.TrainingOccurrenceId, item.TrainingId, item.TrainerId, item.StartsAt, item.PostponedAt)
                    : new NewDateReminderDueIntegrationEvent(
                        item.TrainingSessionId, item.TrainingOccurrenceId, item.TrainingId, item.TrainerId, item.StartsAt, item.PostponedAt),
                cancellationToken);
        }

        if (due.Count > 0)
        {
            await unitOfWork.SaveChangesAsync(cancellationToken);
        }

        return due.Count;
    }
}
