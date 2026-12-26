using TrainingHub.Shared.Application.IntegrationEvents;
using TrainingHub.Shared.Scheduling.Application.Queries;
using TrainingHub.Shared.Scheduling.Domain;

namespace TrainingHub.Shared.Scheduling.Application.Reminders;

/// <summary>
/// A feedback survey about to close, which the ledger does not hold yet (ADR 0221).
/// </summary>
/// <param name="FeedbackSurveyId">The survey.</param>
/// <param name="TrainingSessionId">The completed session it is about.</param>
/// <param name="TrainingId">The training the session delivered.</param>
public sealed record DueFeedbackReminder(Guid FeedbackSurveyId, Guid TrainingSessionId, Guid TrainingId);

/// <summary>
/// The record of the surveys whose participants were already reminded, and the question of which are due
/// (ADR 0221).
/// </summary>
/// <remarks>
/// Held beside the aggregates for the reason of the reminder ledger (ADR 0140): it says what was sent, and no
/// rule of the survey depends on it. It names no participant.
/// </remarks>
public interface IFeedbackReminderLedger
{
    /// <summary>
    /// Answers the surveys that close after <paramref name="now"/> and by <paramref name="until"/>, and were not
    /// reminded of yet, the first to close first.
    /// </summary>
    /// <param name="now">The present instant.</param>
    /// <param name="until">The latest closing that is due a reminder.</param>
    /// <param name="count">The most to answer.</param>
    /// <param name="cancellationToken">A token to cancel the asynchronous operation.</param>
    /// <returns>The surveys, at most <paramref name="count"/>.</returns>
    Task<IReadOnlyList<DueFeedbackReminder>> GetDueAsync(
        DateTimeOffset now, DateTimeOffset until, int count, CancellationToken cancellationToken = default);

    /// <summary>Registers a survey as reminded of, to be written when the unit of work commits.</summary>
    /// <param name="reminder">The survey.</param>
    /// <param name="now">The present instant.</param>
    void Record(DueFeedbackReminder reminder, DateTimeOffset now);
}

/// <summary>
/// The batch that reminds the participants of a survey that it closes in a day, for those who have not answered
/// (ADR 0221) and may still answer (ADR 0225).
/// </summary>
/// <remarks>
/// Written once for both stacks and called by the reminder worker each host runs. A survey is settled whole, in
/// one save: everybody to remind has a fact, and the survey has its line. A survey with nobody to remind is
/// recorded too, so that it is not asked about again at every poll. Whoever deletes their answer after that, or
/// is first marked present after that, is not reminded.
/// </remarks>
public sealed class FeedbackReminders(
    IFeedbackReminderLedger ledger,
    IFeedbackInvitationQuery invitations,
    IIntegrationEventPublisher<ISchedulingUnitOfWork> publisher,
    ISchedulingUnitOfWork unitOfWork,
    TimeProvider timeProvider)
{
    /// <summary>How long before a survey closes its participants are reminded.</summary>
    public static readonly TimeSpan LeadTime = TimeSpan.FromHours(24);

    /// <summary>Records and stages one batch, in one save.</summary>
    /// <param name="batchSize">The most surveys to settle.</param>
    /// <param name="cancellationToken">A token to cancel the asynchronous operation.</param>
    /// <returns>How many surveys were settled. A full batch means more may be due.</returns>
    public async Task<int> StageDueAsync(int batchSize, CancellationToken cancellationToken = default)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(batchSize);

        var now = timeProvider.GetUtcNow();
        var due = await ledger.GetDueAsync(now, now + LeadTime, batchSize, cancellationToken);

        foreach (var survey in due)
        {
            ledger.Record(survey, now);

            var invited = await invitations.GetByTrainingSessionIdAsync(survey.TrainingSessionId, now, cancellationToken);
            foreach (var invitation in invited.Values.Where(invitation => invitation.AsksForAnswer))
            {
                await publisher.PublishAsync(
                    new FeedbackReminderDueIntegrationEvent(invitation.EnrollmentId, survey.TrainingId), cancellationToken);
            }
        }

        if (due.Count > 0)
        {
            await unitOfWork.SaveChangesAsync(cancellationToken);
        }

        return due.Count;
    }
}
