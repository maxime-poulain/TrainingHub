using TrainingHub.Shared.Application.IntegrationEvents;
using TrainingHub.Shared.Application.Notifications;
using TrainingHub.Shared.Scheduling.Application.Queries;

namespace TrainingHub.Shared.Scheduling.Application.IntegrationEventHandlers;

/// <summary>
/// A separate outbox consumer keeps an email failure from delaying the time-sensitive text.
/// </summary>
public sealed class TextParticipantsWhenTrainingOccurrenceRescheduledIntegrationEventHandler(
    IParticipantAccountQuery participants,
    INotificationComposer composer,
    ISmsSender smsSender,
    TimeProvider clock)
    : IIntegrationEventHandler<TrainingOccurrenceRescheduledIntegrationEvent>
{
    /// <inheritdoc />
    public string ConsumerName => "TextParticipantsOfReschedule";

    /// <inheritdoc />
    public async Task HandleAsync(TrainingOccurrenceRescheduledIntegrationEvent integrationEvent, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(integrationEvent);

        var now = clock.GetUtcNow();
        if (now >= integrationEvent.PreviousStartsAt || now >= integrationEvent.NewStartsAt)
        {
            return;
        }

        var accounts = await participants.GetByTrainingSessionIdAsync(integrationEvent.TrainingSessionId, cancellationToken);
        foreach (var account in accounts.Where(account => account.CanceledEnrollmentId is null))
        {
            var text = composer.RescheduleText(account.Language, integrationEvent.PreviousStartsAt, integrationEvent.NewStartsAt);
            await smsSender.SendAsync(account.AccountId, text, cancellationToken);
        }
    }
}
