using TrainingHub.Shared.Application.IntegrationEvents;
using TrainingHub.Shared.Application.Notifications;
using TrainingHub.Shared.Application.Queries;
using TrainingHub.Shared.Scheduling.Application.Queries;

namespace TrainingHub.Shared.Scheduling.Application.IntegrationEventHandlers;

/// <summary>
/// Tells each participant expected in the room for a class that it is held in another place, and
/// warns whoever has too little time to get there or away (ADR 0195).
/// </summary>
/// <remarks>
/// Whoever follows the class remotely has nothing to do, and is not written to.
/// </remarks>
public sealed class NotifyParticipantsWhenTrainingOccurrenceVenueChangedIntegrationEventHandler(
    IParticipantAccountQuery participants,
    ITrainingTitleQuery titleQuery,
    INotificationComposer composer,
    IEmailSender emailSender)
    : IIntegrationEventHandler<TrainingOccurrenceVenueChangedIntegrationEvent>
{
    /// <inheritdoc />
    public string ConsumerName => "NotifyParticipantsOfVenueChange";

    /// <inheritdoc />
    public async Task HandleAsync(TrainingOccurrenceVenueChangedIntegrationEvent integrationEvent, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(integrationEvent);

        if (await participants.GetForVenueChangeAsync(integrationEvent.TrainingSessionId, integrationEvent.TrainingOccurrenceId,
                integrationEvent.ChangedAt, cancellationToken) is not { Participants.Count: > 0 } moved)
        {
            return;
        }

        var title = await titleQuery.TitleOfAsync(integrationEvent.TrainingId, cancellationToken);
        var overlaps = await participants.GetOverlappingCommitmentsAsync(integrationEvent.TrainingSessionId,
            integrationEvent.TrainingOccurrenceId, moved.Class.Schedule.StartsAt, moved.Class.Schedule.EndsAt, cancellationToken);

        foreach (var participant in moved.Participants)
        {
            var notice = composer.OccurrenceVenueChanged(participant.Language, participant.Addressee, title, moved.Class,
                moved.MayFollowRemotely, overlaps.Travel.GetValueOrDefault(participant.AccountId));
            await emailSender.SendAsync(new EmailMessage(participant.EmailAddress, notice.Subject, notice.Body), cancellationToken);
        }
    }
}
