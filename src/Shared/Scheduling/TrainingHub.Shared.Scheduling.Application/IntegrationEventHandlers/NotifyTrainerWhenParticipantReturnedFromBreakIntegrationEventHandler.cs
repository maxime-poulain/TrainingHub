using Microsoft.Extensions.Logging;
using TrainingHub.Shared.Application.IntegrationEvents;
using TrainingHub.Shared.Application.Notifications;
using TrainingHub.Shared.Application.Queries;
using TrainingHub.Shared.Scheduling.Application.Queries;

namespace TrainingHub.Shared.Scheduling.Application.IntegrationEventHandlers;

/// <summary>Tells the responsible trainer that a participant came back early (ADR 0199).</summary>
public sealed class NotifyTrainerWhenParticipantReturnedFromBreakIntegrationEventHandler(
    ITrainerAccountQuery trainerQuery,
    IParticipantAccountQuery participantQuery,
    ITrainingTitleQuery titleQuery,
    INotificationComposer composer,
    IEmailSender emailSender,
    ILogger<NotifyTrainerWhenParticipantReturnedFromBreakIntegrationEventHandler> logger)
    : IIntegrationEventHandler<ParticipantReturnedFromBreakIntegrationEvent>
{
    /// <inheritdoc />
    public string ConsumerName => "NotifyTrainerOfReturnFromBreak";

    /// <summary>
    /// Runs the reaction to a delivered fact.
    /// </summary>
    /// <param name="integrationEvent">The fact, deserialized from its envelope.</param>
    /// <param name="cancellationToken">A token to cancel the asynchronous operation.</param>
    public async Task HandleAsync(ParticipantReturnedFromBreakIntegrationEvent integrationEvent, CancellationToken cancellationToken)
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

        var (trainer, trainerName, participant) = accounts;
        var title = await titleQuery.TitleOfAsync(integrationEvent.TrainingId, cancellationToken);
        var notification = composer.ReturnedFromBreakForTheTrainer(
            trainer.Language, trainerName, participant, title, integrationEvent.RestoredClasses, integrationEvent.NextStart);

        await emailSender.SendAsync(
            new EmailMessage(trainer.EmailAddress, notification.Subject, notification.Body),
            cancellationToken);
    }
}
