using Microsoft.Extensions.Logging;
using TrainingHub.Shared.Application.IntegrationEvents;
using TrainingHub.Shared.Application.Notifications;
using TrainingHub.Shared.Application.Queries;
using TrainingHub.Shared.Scheduling.Application.Queries;

namespace TrainingHub.Shared.Scheduling.Application.IntegrationEventHandlers;

/// <summary>
/// Tells a trainer that a participant changed the seat they hold for one occurrence of one of their
/// sessions, and how full the room is on that occurrence (ADR 0143).
/// </summary>
/// <remarks>
/// It goes to the account the trainer signs in with, asked of the Catalog through the port no
/// context owns (ADR 0116, ADR 0120), in the trainer's language. It names the participant as the
/// list of participants already does. A trainer, or a participant, with no account left is not a
/// transient failure: nothing is sent, and nothing is retried (ADR 0033).
/// </remarks>
public sealed class NotifyTrainerWhenParticipantChangedSeatIntegrationEventHandler(
    ITrainerAccountQuery trainerQuery,
    IParticipantAccountQuery participantQuery,
    ITrainingTitleQuery titleQuery,
    INotificationComposer composer,
    IEmailSender emailSender,
    ILogger<NotifyTrainerWhenParticipantChangedSeatIntegrationEventHandler> logger)
    : IIntegrationEventHandler<ParticipantChangedSeatIntegrationEvent>
{
    /// <inheritdoc />
    public string ConsumerName => "NotifyTrainerOfSeatChange";

    /// <summary>
    /// Runs the reaction to a delivered fact.
    /// </summary>
    /// <param name="integrationEvent">The fact, deserialized from its envelope.</param>
    /// <param name="cancellationToken">A token to cancel the asynchronous operation.</param>
    public async Task HandleAsync(ParticipantChangedSeatIntegrationEvent integrationEvent, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(integrationEvent);

        if (await SeatNoticeReading.AccountsAsync(
                (integrationEvent.EnrollmentId, integrationEvent.TrainerId, integrationEvent.ParticipantId),
                trainerQuery,
                participantQuery,
                logger,
                cancellationToken) is not { } accounts)
        {
            return;
        }

        var trainer = accounts.Trainer;
        var notification = composer.ParticipantChangedSeatForTheTrainer(
            trainer.Language,
            accounts.TrainerName,
            accounts.Participant,
            await SeatNoticeReading.ChangeOfAsync(integrationEvent, titleQuery, cancellationToken));

        await emailSender.SendAsync(
            new EmailMessage(trainer.EmailAddress, notification.Subject, notification.Body),
            cancellationToken);
    }
}
