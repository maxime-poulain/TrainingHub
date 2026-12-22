using Microsoft.Extensions.Logging;
using TrainingHub.Shared.Application.IntegrationEvents;
using TrainingHub.Shared.Application.Notifications;
using TrainingHub.Shared.Application.Queries;
using TrainingHub.Shared.Scheduling.Application.Queries;

namespace TrainingHub.Shared.Scheduling.Application.IntegrationEventHandlers;

/// <summary>Tells the responsible trainer that a participant will not attend a class they moved (ADR 0196).</summary>
public sealed class NotifyTrainerWhenParticipantDeclinedOccurrenceIntegrationEventHandler(
    ITrainerAccountQuery trainerQuery,
    IParticipantAccountQuery participantQuery,
    ITrainingTitleQuery titleQuery,
    INotificationComposer composer,
    IEmailSender emailSender,
    ILogger<NotifyTrainerWhenParticipantDeclinedOccurrenceIntegrationEventHandler> logger)
    : IIntegrationEventHandler<ParticipantDeclinedOccurrenceIntegrationEvent>
{
    /// <inheritdoc />
    public string ConsumerName => "NotifyTrainerOfDeclinedOccurrence";

    /// <summary>
    /// Runs the reaction to a delivered fact.
    /// </summary>
    /// <param name="integrationEvent">The fact, deserialized from its envelope.</param>
    /// <param name="cancellationToken">A token to cancel the asynchronous operation.</param>
    public async Task HandleAsync(ParticipantDeclinedOccurrenceIntegrationEvent integrationEvent, CancellationToken cancellationToken)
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

        var notification = composer.OccurrenceDeclinedForTheTrainer(
            trainer.Language,
            trainerName,
            participant,
            await titleQuery.TitleOfAsync(integrationEvent.TrainingId, cancellationToken),
            new NoticeSchedule(integrationEvent.StartsAt, integrationEvent.EndsAt));

        await emailSender.SendAsync(
            new EmailMessage(trainer.EmailAddress, notification.Subject, notification.Body),
            cancellationToken);
    }
}
