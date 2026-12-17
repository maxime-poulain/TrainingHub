using Microsoft.Extensions.Logging;
using TrainingHub.Shared.Application.IntegrationEvents;
using TrainingHub.Shared.Application.Notifications;
using TrainingHub.Shared.Application.Queries;
using TrainingHub.Shared.Scheduling.Application.Queries;

namespace TrainingHub.Shared.Scheduling.Application.IntegrationEventHandlers;

/// <summary>
/// Tells a trainer that the system has called off one of their sessions, and why.
/// </summary>
/// <remarks>
/// Only when the system decided it: a session below its minimum when its enrollment closed
/// (ADR 0121), or a training or a trainer leaving the catalog (ADR 0118). A trainer who canceled
/// their own session has nothing to learn from a notice about it.
/// <para>
/// It goes to the account the trainer signs in with, asked of the Catalog through the port no
/// context owns, since Scheduling names a trainer by the catalog's identifier (ADR 0116, ADR 0120,
/// ADR 0132). A trainer who is gone, deleted with the account, is not written to.
/// </para>
/// </remarks>
public sealed class NotifyTrainerWhenTrainingSessionCanceledIntegrationEventHandler(
    ITrainerAccountQuery accountQuery,
    IParticipantAccountQuery participantQuery,
    ITrainingTitleQuery titleQuery,
    INotificationComposer composer,
    IEmailSender emailSender,
    ILogger<NotifyTrainerWhenTrainingSessionCanceledIntegrationEventHandler> logger)
    : IIntegrationEventHandler<TrainingSessionCanceledIntegrationEvent>
{
    /// <inheritdoc />
    public string ConsumerName => "NotifyTrainerOfCancellation";

    /// <summary>
    /// Runs the reaction to a delivered fact.
    /// </summary>
    /// <param name="integrationEvent">The fact, deserialized from its envelope.</param>
    /// <param name="cancellationToken">A token to cancel the asynchronous operation.</param>
    public async Task HandleAsync(TrainingSessionCanceledIntegrationEvent integrationEvent, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(integrationEvent);

        if (!integrationEvent.CanceledByTheSystem)
        {
            return;
        }

        var account = await accountQuery.GetByTrainerIdAsync(integrationEvent.TrainerId, cancellationToken);

        if (account is null)
        {
            // Nothing to retry against: a trainer with no account left is not a transient failure,
            // and throwing would spend this consumer's whole budget re-reading the same absence
            // (ADR 0033).
            logger.LogWarning(
                "Session {TrainingSessionId} was canceled but its trainer {TrainerId} has no account to notify.",
                integrationEvent.TrainingSessionId,
                integrationEvent.TrainerId);

            return;
        }

        var title = await titleQuery.TitleOfAsync(integrationEvent.TrainingId, cancellationToken);

        // Whether anybody is told beside the trainer: a session canceled for its minimum often had
        // nobody, and the notice says only what is true.
        var participants = await participantQuery.GetByTrainingSessionIdAsync(
            integrationEvent.TrainingSessionId,
            cancellationToken);

        var notification = composer.SessionCanceledForItsTrainer(
            account.Language,
            $"{account.Firstname} {account.Lastname}",
            title,
            integrationEvent.StartsAt,
            integrationEvent.Cause,
            participants.Count > 0);

        await emailSender.SendAsync(
            new EmailMessage(account.EmailAddress, notification.Subject, notification.Body),
            cancellationToken);
    }
}
