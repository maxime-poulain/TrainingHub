using Microsoft.Extensions.Logging;
using TrainingHub.Shared.Application.IntegrationEvents;
using TrainingHub.Shared.Application.Notifications;
using TrainingHub.Shared.Application.Queries;
using TrainingHub.Shared.Scheduling.Application.Queries;

namespace TrainingHub.Shared.Scheduling.Application.IntegrationEventHandlers;

/// <summary>
/// Tells a trainer that a member gave their seat back in one of their sessions, and how many seats of that kind are
/// now taken (ADR 0136).
/// </summary>
/// <remarks>
/// It goes to the account the trainer signs in with, asked of the Catalog through the port no
/// context owns (ADR 0116, ADR 0120), in the trainer's language. It names the participant as the
/// list of participants already does. A trainer, or a participant, with no account left is not a
/// transient failure: nothing is sent, and nothing is retried (ADR 0033).
/// </remarks>
public sealed class NotifyTrainerWhenParticipantWithdrewIntegrationEventHandler(
    ITrainerAccountQuery trainerQuery,
    IParticipantAccountQuery participantQuery,
    ITrainingTitleQuery titleQuery,
    INotificationComposer composer,
    IEmailSender emailSender,
    ILogger<NotifyTrainerWhenParticipantWithdrewIntegrationEventHandler> logger)
    : IIntegrationEventHandler<ParticipantWithdrewIntegrationEvent>
{
    /// <inheritdoc />
    public string ConsumerName => "NotifyTrainerOfWithdrawal";

    /// <summary>
    /// Runs the reaction to a delivered fact.
    /// </summary>
    /// <param name="integrationEvent">The fact, deserialized from its envelope.</param>
    /// <param name="cancellationToken">A token to cancel the asynchronous operation.</param>
    public async Task HandleAsync(ParticipantWithdrewIntegrationEvent integrationEvent, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(integrationEvent);

        if (await SeatNoticeReading.ForTheTrainerAsync(
                integrationEvent, trainerQuery, participantQuery, titleQuery, logger, cancellationToken) is not { } read)
        {
            return;
        }

        var trainer = read.Trainer;
        var notification = composer.ParticipantWithdrewForTheTrainer(trainer.Language, read.TrainerName, read.Participant, read.Seat);

        await emailSender.SendAsync(
            new EmailMessage(trainer.EmailAddress, notification.Subject, notification.Body),
            cancellationToken);
    }
}
