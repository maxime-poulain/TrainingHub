using Microsoft.Extensions.Logging;
using TrainingHub.Shared.Application.IntegrationEvents;
using TrainingHub.Shared.Application.Notifications;
using TrainingHub.Shared.Application.Queries;
using TrainingHub.Shared.Scheduling.Application.Queries;

namespace TrainingHub.Shared.Scheduling.Application.IntegrationEventHandlers;

/// <summary>
/// Tells the administration that a class still has no new date a week after its trainer was
/// reminded (ADR 0197).
/// </summary>
/// <remarks>
/// Every account of the administration is written to, each in its own language. The class is read
/// again first, as for the trainer's reminder.
/// </remarks>
public sealed class AlertAdministrationWhenNewDateEscalationDueIntegrationEventHandler(
    IPendingDateQuery pendingDates,
    IAdministrationAccountQuery administration,
    ITrainingTitleQuery titleQuery,
    INotificationComposer composer,
    IEmailSender emailSender,
    ILogger<AlertAdministrationWhenNewDateEscalationDueIntegrationEventHandler> logger)
    : IIntegrationEventHandler<NewDateEscalationDueIntegrationEvent>
{
    /// <inheritdoc />
    public string ConsumerName => "AlertAdministrationOfPendingDate";

    /// <inheritdoc />
    public async Task HandleAsync(NewDateEscalationDueIntegrationEvent integrationEvent, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(integrationEvent);

        if (!await pendingDates.IsPendingAsync(integrationEvent.TrainingSessionId, integrationEvent.TrainingOccurrenceId,
                integrationEvent.PostponedAt, cancellationToken))
        {
            return;
        }

        var accounts = await administration.GetAllAsync(cancellationToken);
        if (accounts.Count == 0)
        {
            logger.LogWarning(
                "Occurrence {TrainingOccurrenceId} awaits a new date and no administration account can be told.",
                integrationEvent.TrainingOccurrenceId);
            return;
        }

        var title = await titleQuery.TitleOfAsync(integrationEvent.TrainingId, cancellationToken);
        foreach (var account in accounts)
        {
            var notice = composer.NewDateEscalation(
                account.Language, title, integrationEvent.StartsAt, integrationEvent.PostponedAt);
            await emailSender.SendAsync(new EmailMessage(account.EmailAddress, notice.Subject, notice.Body), cancellationToken);
        }
    }
}
