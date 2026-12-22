using Microsoft.Extensions.Logging;
using TrainingHub.Shared.Application.IntegrationEvents;
using TrainingHub.Shared.Application.Notifications;
using TrainingHub.Shared.Application.Queries;
using TrainingHub.Shared.Scheduling.Application.Queries;

namespace TrainingHub.Shared.Scheduling.Application.IntegrationEventHandlers;

/// <summary>
/// Tells the trainer that a participant asks to make up a class, will come, or gave their place up
/// (ADR 0200). The trainer's own answers need no notice.
/// </summary>
public sealed class NotifyTrainerWhenMakeUpChangedIntegrationEventHandler(
    ITrainerAccountQuery trainerQuery,
    IParticipantAccountQuery participantQuery,
    ITrainingTitleQuery titleQuery,
    INotificationComposer composer,
    IEmailSender emailSender,
    ILogger<NotifyTrainerWhenMakeUpChangedIntegrationEventHandler> logger)
    : IIntegrationEventHandler<MakeUpChangedIntegrationEvent>
{
    /// <inheritdoc />
    public string ConsumerName => "NotifyTrainerOfMakeUp";

    /// <summary>
    /// Runs the reaction to a delivered fact.
    /// </summary>
    /// <param name="integrationEvent">The fact, deserialized from its envelope.</param>
    /// <param name="cancellationToken">A token to cancel the asynchronous operation.</param>
    public async Task HandleAsync(MakeUpChangedIntegrationEvent integrationEvent, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(integrationEvent);

        if (integrationEvent.Step is not ("Requested" or "Booked" or "Canceled" or "Reopened")
            || await SeatNoticeReading.AccountsAsync(
                (integrationEvent.EnrollmentId, integrationEvent.TrainerId, integrationEvent.ParticipantId),
                trainerQuery,
                participantQuery,
                logger,
                cancellationToken) is not { } accounts)
        {
            return;
        }

        var (trainer, trainerName, participant) = accounts;
        var notification = composer.MakeUpChangedForTheTrainer(
            trainer.Language,
            trainerName,
            participant,
            await integrationEvent.ToNoticeAsync(titleQuery, cancellationToken));

        await emailSender.SendAsync(
            new EmailMessage(trainer.EmailAddress, notification.Subject, notification.Body),
            cancellationToken);
    }
}
