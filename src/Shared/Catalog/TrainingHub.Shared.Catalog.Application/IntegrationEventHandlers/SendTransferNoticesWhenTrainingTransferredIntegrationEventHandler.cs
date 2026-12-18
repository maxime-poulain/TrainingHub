using Microsoft.Extensions.Logging;
using TrainingHub.Shared.Application.IntegrationEvents;
using TrainingHub.Shared.Application.Notifications;
using TrainingHub.Shared.Application.Queries;

namespace TrainingHub.Shared.Catalog.Application.IntegrationEventHandlers;

/// <summary>
/// Tells both trainers that a training changed hands: the one who gave it, and the one who received
/// it, each in their own language (ADR 0155).
/// </summary>
/// <remarks>
/// A transfer asks nothing of its recipient, so the training used to appear in their list with no
/// word about where it came from, and leave the giver's without a trace either side could keep. The
/// fact names both trainers and not the title, which is read here, at delivery, as every notice
/// reads what it names (ADR 0056).
/// <para>
/// Each side is told on its own: an account the query cannot find is logged and skipped, and the
/// other side is still told. A training gone since is told to nobody, since there is nothing left
/// to name. Nothing throws for an absence that a retry would read again (ADR 0033, ADR 0034).
/// </para>
/// </remarks>
public sealed class SendTransferNoticesWhenTrainingTransferredIntegrationEventHandler(
    ITrainingTitleQuery titleQuery,
    ITrainerAccountQuery accountQuery,
    INotificationComposer composer,
    IEmailSender emailSender,
    ILogger<SendTransferNoticesWhenTrainingTransferredIntegrationEventHandler> logger)
    : IIntegrationEventHandler<TrainingTransferredIntegrationEvent>
{
    /// <inheritdoc />
    public string ConsumerName => "SendTransferNotices";

    /// <summary>
    /// Runs the reaction to a delivered fact.
    /// </summary>
    /// <param name="integrationEvent">The fact, deserialized from its envelope.</param>
    /// <param name="cancellationToken">A token to cancel the asynchronous operation.</param>
    public async Task HandleAsync(TrainingTransferredIntegrationEvent integrationEvent, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(integrationEvent);

        var titles = await titleQuery.FindTitlesAsync([integrationEvent.TrainingId], cancellationToken);

        if (!titles.TryGetValue(integrationEvent.TrainingId, out var title))
        {
            logger.LogWarning(
                "Training {TrainingId} changed hands and is gone since; nobody is told of the transfer.",
                integrationEvent.TrainingId);

            return;
        }

        var giver = await accountQuery.GetByTrainerIdAsync(integrationEvent.FormerTrainerId, cancellationToken);
        var recipient = await accountQuery.GetByTrainerIdAsync(integrationEvent.NewTrainerId, cancellationToken);

        if (giver is not null)
        {
            var notification = composer.TrainingHandedOver(
                giver.Language, NameOf(giver), title, recipient is null ? null : NameOf(recipient));

            await emailSender.SendAsync(
                new EmailMessage(giver.EmailAddress, notification.Subject, notification.Body), cancellationToken);
        }
        else
        {
            LogNobodyToTell(integrationEvent.TrainingId, integrationEvent.FormerTrainerId);
        }

        if (recipient is not null)
        {
            var notification = composer.TrainingReceived(
                recipient.Language, NameOf(recipient), title, giver is null ? null : NameOf(giver));

            await emailSender.SendAsync(
                new EmailMessage(recipient.EmailAddress, notification.Subject, notification.Body), cancellationToken);
        }
        else
        {
            LogNobodyToTell(integrationEvent.TrainingId, integrationEvent.NewTrainerId);
        }
    }

    private static string NameOf(TrainerAccountDto account) => $"{account.Firstname} {account.Lastname}";

    private void LogNobodyToTell(Guid trainingId, Guid trainerId) =>
        logger.LogWarning(
            "Training {TrainingId} changed hands, and trainer {TrainerId} has no account to tell.",
            trainingId,
            trainerId);
}
