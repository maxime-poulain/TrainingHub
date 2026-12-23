using TrainingHub.Shared.Application.IntegrationEvents;
using TrainingHub.Shared.Application.Notifications;
using TrainingHub.Shared.Application.Queries;
using TrainingHub.Shared.Scheduling.Application.Queries;

namespace TrainingHub.Shared.Scheduling.Application.IntegrationEventHandlers;

/// <summary>
/// Tells the confirmed participants that one class will not take place and that the others go on.
/// </summary>
public sealed class NotifyParticipantsWhenTrainingOccurrenceCanceledIntegrationEventHandler(
    IParticipantAccountQuery participants,
    ITrainingTitleQuery titleQuery,
    INotificationComposer composer,
    IEmailSender emailSender)
    : IIntegrationEventHandler<TrainingOccurrenceCanceledIntegrationEvent>
{
    /// <inheritdoc />
    public string ConsumerName => "NotifyParticipantsOfOccurrenceCancellation";

    /// <inheritdoc />
    public async Task HandleAsync(TrainingOccurrenceCanceledIntegrationEvent integrationEvent, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(integrationEvent);

        var accounts = await participants.GetForOccurrenceCancellationAsync(
            integrationEvent.TrainingSessionId, integrationEvent.TrainingOccurrenceId, cancellationToken);
        if (accounts.Count == 0)
        {
            return;
        }

        var title = await titleQuery.TitleOfAsync(integrationEvent.TrainingId, cancellationToken);
        foreach (var account in accounts)
        {
            var notice = composer.OccurrenceCanceled(
                account.Language, account.Addressee, title, integrationEvent.StartsAt, integrationEvent.Cause, account.SeatHasAPrice);
            await emailSender.SendAsync(new EmailMessage(account.EmailAddress, notice.Subject, notice.Body), cancellationToken);
        }
    }
}
