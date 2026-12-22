using Microsoft.Extensions.Logging;
using TrainingHub.Shared.Application.IntegrationEvents;
using TrainingHub.Shared.Application.Notifications;
using TrainingHub.Shared.Application.Queries;
using TrainingHub.Shared.Scheduling.Application.Queries;

namespace TrainingHub.Shared.Scheduling.Application.IntegrationEventHandlers;

/// <summary>
/// Tells the trainer responsible for the session, and the colleague who teaches the class, where it
/// is held from now on (ADR 0195).
/// </summary>
/// <remarks>
/// The administration may have decided it, and the fact does not say who did, so the responsible
/// trainer is always told, as they are of a cancellation. A participant's accommodation request
/// is only said to need checking: what it asks for, and for whom, is read on the site (ADR 0202).
/// </remarks>
public sealed class NotifyTrainersWhenTrainingOccurrenceVenueChangedIntegrationEventHandler(
    IParticipantAccountQuery participants,
    ITrainerAccountQuery trainers,
    ITrainingTitleQuery titleQuery,
    INotificationComposer composer,
    IEmailSender emailSender,
    ILogger<NotifyTrainersWhenTrainingOccurrenceVenueChangedIntegrationEventHandler> logger)
    : IIntegrationEventHandler<TrainingOccurrenceVenueChangedIntegrationEvent>
{
    /// <inheritdoc />
    public string ConsumerName => "NotifyTrainersOfVenueChange";

    /// <inheritdoc />
    public async Task HandleAsync(TrainingOccurrenceVenueChangedIntegrationEvent integrationEvent, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(integrationEvent);

        if (await participants.GetForVenueChangeAsync(integrationEvent.TrainingSessionId, integrationEvent.TrainingOccurrenceId,
                integrationEvent.ChangedAt, cancellationToken) is not { } moved)
        {
            return;
        }

        var title = await titleQuery.TitleOfAsync(integrationEvent.TrainingId, cancellationToken);
        foreach (var trainerId in new[] { integrationEvent.TrainerId, integrationEvent.AssignedTrainerId }.Distinct())
        {
            if (await trainers.GetByTrainerIdAsync(trainerId, cancellationToken) is not { } trainer)
            {
                logger.LogWarning(
                    "Occurrence {TrainingOccurrenceId} moved to another place but trainer {TrainerId} has no account to notify.",
                    integrationEvent.TrainingOccurrenceId, trainerId);
                continue;
            }

            var notice = composer.OccurrenceVenueChangedForItsTrainer(
                trainer.Language, $"{trainer.Firstname} {trainer.Lastname}", title, moved.Class,
                moved.TrainersWithRequestsToCheck.Contains(trainerId));
            await emailSender.SendAsync(new EmailMessage(trainer.EmailAddress, notice.Subject, notice.Body), cancellationToken);
        }
    }
}
