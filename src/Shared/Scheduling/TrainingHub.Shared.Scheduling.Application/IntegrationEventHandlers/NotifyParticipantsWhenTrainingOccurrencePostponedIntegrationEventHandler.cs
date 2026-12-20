using TrainingHub.Shared.Application.IntegrationEvents;
using TrainingHub.Shared.Application.Notifications;
using TrainingHub.Shared.Application.Queries;
using TrainingHub.Shared.Scheduling.Application.Queries;

namespace TrainingHub.Shared.Scheduling.Application.IntegrationEventHandlers;

/// <summary>
/// Warns confirmed participants that the class will not go ahead and a new date will follow.
/// </summary>
public sealed class NotifyParticipantsWhenTrainingOccurrencePostponedIntegrationEventHandler(
    IParticipantAccountQuery participants,
    ITrainingTitleQuery titleQuery,
    INotificationComposer composer,
    IEmailSender emailSender)
    : IIntegrationEventHandler<TrainingOccurrencePostponedIntegrationEvent>
{
    /// <inheritdoc />
    public string ConsumerName => "NotifyParticipantsOfPostponement";

    /// <summary>
    /// Runs the reaction to a delivered fact.
    /// </summary>
    /// <param name="integrationEvent">The fact, deserialized from its envelope.</param>
    /// <param name="cancellationToken">A token to cancel the asynchronous operation.</param>
    public async Task HandleAsync(TrainingOccurrencePostponedIntegrationEvent integrationEvent, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(integrationEvent);

        var accounts = await participants.GetForPostponementAsync(
            integrationEvent.TrainingSessionId, integrationEvent.TrainingOccurrenceId, integrationEvent.StartsAt, cancellationToken);
        if (accounts.Count == 0)
        {
            return;
        }

        var title = await titleQuery.TitleOfAsync(integrationEvent.TrainingId, cancellationToken);
        foreach (var account in accounts)
        {
            var notice = composer.OccurrencePostponed(account.Language, account.Addressee, title, integrationEvent.StartsAt);
            await emailSender.SendAsync(new EmailMessage(account.EmailAddress, notice.Subject, notice.Body), cancellationToken);
        }
    }
}
