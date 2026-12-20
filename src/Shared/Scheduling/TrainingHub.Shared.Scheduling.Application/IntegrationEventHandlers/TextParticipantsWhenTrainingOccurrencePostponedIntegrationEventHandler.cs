using TrainingHub.Shared.Application.IntegrationEvents;
using TrainingHub.Shared.Application.Notifications;
using TrainingHub.Shared.Application.Queries;
using TrainingHub.Shared.Scheduling.Application.Queries;

namespace TrainingHub.Shared.Scheduling.Application.IntegrationEventHandlers;

/// <summary>
/// Sends an independent simulated text, including when the postponement is decided at the start.
/// </summary>
public sealed class TextParticipantsWhenTrainingOccurrencePostponedIntegrationEventHandler(
    IParticipantAccountQuery participants,
    ITrainingTitleQuery titleQuery,
    INotificationComposer composer,
    ISmsSender smsSender)
    : IIntegrationEventHandler<TrainingOccurrencePostponedIntegrationEvent>
{
    /// <inheritdoc />
    public string ConsumerName => "TextParticipantsOfPostponement";

    /// <inheritdoc />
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
            var text = composer.OccurrencePostponedText(account.Language, title, integrationEvent.StartsAt);
            await smsSender.SendAsync(account.AccountId, text, cancellationToken);
        }
    }
}
