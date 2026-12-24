using Microsoft.Extensions.Logging;
using TrainingHub.Shared.Application.IntegrationEvents;
using TrainingHub.Shared.Application.Notifications;
using TrainingHub.Shared.Application.Queries;
using TrainingHub.Shared.Scheduling.Application.Queries;

namespace TrainingHub.Shared.Scheduling.Application.IntegrationEventHandlers;

/// <summary>
/// Tells the trainer responsible for the session, and the colleague who was to teach the class,
/// that it was called off and that its time slot is free again.
/// </summary>
/// <remarks>
/// The administration may have decided it, and the fact does not say who did, so the responsible
/// trainer is always told, as they are of a postponement. A colleague who was asked to give the class
/// back reads here that they need not answer, and receives no other email about it (NOT-55).
/// </remarks>
public sealed class NotifyTrainersWhenTrainingOccurrenceCanceledIntegrationEventHandler(
    ITrainerAccountQuery trainers,
    ITrainingTitleQuery titleQuery,
    INotificationComposer composer,
    IEmailSender emailSender,
    ILogger<NotifyTrainersWhenTrainingOccurrenceCanceledIntegrationEventHandler> logger)
    : IIntegrationEventHandler<TrainingOccurrenceCanceledIntegrationEvent>
{
    /// <inheritdoc />
    public string ConsumerName => "NotifyTrainersOfOccurrenceCancellation";

    /// <inheritdoc />
    public async Task HandleAsync(TrainingOccurrenceCanceledIntegrationEvent integrationEvent, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(integrationEvent);

        var title = await titleQuery.TitleOfAsync(integrationEvent.TrainingId, cancellationToken);
        foreach (var trainerId in new[] { integrationEvent.TrainerId, integrationEvent.AssignedTrainerId }.Distinct())
        {
            if (await trainers.GetByTrainerIdAsync(trainerId, cancellationToken) is not { } trainer)
            {
                logger.LogWarning(
                    "Occurrence {TrainingOccurrenceId} was canceled but trainer {TrainerId} has no account to notify.",
                    integrationEvent.TrainingOccurrenceId, trainerId);
                continue;
            }

            var notice = composer.OccurrenceCanceledForItsTrainer(
                trainer.Language, $"{trainer.Firstname} {trainer.Lastname}", title, integrationEvent.StartsAt, integrationEvent.Cause,
                wasAskedBack: integrationEvent.WasAskedBack && trainerId == integrationEvent.AssignedTrainerId);
            await emailSender.SendAsync(new EmailMessage(trainer.EmailAddress, notice.Subject, notice.Body), cancellationToken);
        }
    }
}
