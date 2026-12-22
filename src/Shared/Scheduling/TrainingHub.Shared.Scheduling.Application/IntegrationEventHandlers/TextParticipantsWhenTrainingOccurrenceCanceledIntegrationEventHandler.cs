using TrainingHub.Shared.Application.IntegrationEvents;
using TrainingHub.Shared.Application.Notifications;
using TrainingHub.Shared.Application.Queries;
using TrainingHub.Shared.Scheduling.Application.Queries;

namespace TrainingHub.Shared.Scheduling.Application.IntegrationEventHandlers;

/// <summary>
/// Sends an independent simulated text, since a class can be called off shortly before it starts.
/// </summary>
public sealed class TextParticipantsWhenTrainingOccurrenceCanceledIntegrationEventHandler(
    IParticipantAccountQuery participants,
    ITrainingTitleQuery titleQuery,
    INotificationComposer composer,
    ISmsSender smsSender)
    : IIntegrationEventHandler<TrainingOccurrenceCanceledIntegrationEvent>
{
    /// <inheritdoc />
    public string ConsumerName => "TextParticipantsOfOccurrenceCancellation";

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
            var text = composer.OccurrenceCanceledText(account.Language, title, integrationEvent.StartsAt);
            await smsSender.SendAsync(account.AccountId, text, cancellationToken);
        }
    }
}
