using Microsoft.Extensions.Logging;
using TrainingHub.Shared.Application.IntegrationEvents;
using TrainingHub.Shared.Application.Notifications;
using TrainingHub.Shared.Application.Queries;
using TrainingHub.Shared.Scheduling.Application.Queries;

namespace TrainingHub.Shared.Scheduling.Application.IntegrationEventHandlers;

/// <summary>
/// Reminds the responsible trainer that a class they postponed still has no new date (ADR 0197).
/// </summary>
/// <remarks>
/// The class is read again first: a delivery retried after a date was set, or after the class or its
/// session was canceled, writes nothing.
/// </remarks>
public sealed class RemindTrainerWhenNewDateReminderDueIntegrationEventHandler(
    IPendingDateQuery pendingDates,
    ITrainerAccountQuery trainers,
    ITrainingTitleQuery titleQuery,
    INotificationComposer composer,
    IEmailSender emailSender,
    ILogger<RemindTrainerWhenNewDateReminderDueIntegrationEventHandler> logger)
    : IIntegrationEventHandler<NewDateReminderDueIntegrationEvent>
{
    /// <inheritdoc />
    public string ConsumerName => "RemindTrainerOfPendingDate";

    /// <inheritdoc />
    public async Task HandleAsync(NewDateReminderDueIntegrationEvent integrationEvent, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(integrationEvent);

        if (!await pendingDates.IsPendingAsync(integrationEvent.TrainingSessionId, integrationEvent.TrainingOccurrenceId,
                integrationEvent.PostponedAt, cancellationToken))
        {
            return;
        }

        if (await trainers.GetByTrainerIdAsync(integrationEvent.TrainerId, cancellationToken) is not { } trainer)
        {
            logger.LogWarning(
                "Occurrence {TrainingOccurrenceId} awaits a new date but trainer {TrainerId} has no account to remind.",
                integrationEvent.TrainingOccurrenceId, integrationEvent.TrainerId);
            return;
        }

        var notice = composer.NewDateReminder(
            trainer.Language,
            $"{trainer.Firstname} {trainer.Lastname}",
            await titleQuery.TitleOfAsync(integrationEvent.TrainingId, cancellationToken),
            integrationEvent.StartsAt,
            integrationEvent.PostponedAt,
            integrationEvent.TrainingSessionId);
        await emailSender.SendAsync(new EmailMessage(trainer.EmailAddress, notice.Subject, notice.Body), cancellationToken);
    }
}
