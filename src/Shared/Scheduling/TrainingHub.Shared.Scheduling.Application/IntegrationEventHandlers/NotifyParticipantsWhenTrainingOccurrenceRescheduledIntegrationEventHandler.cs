using TrainingHub.Shared.Application.IntegrationEvents;
using TrainingHub.Shared.Application.Notifications;
using TrainingHub.Shared.Application.Queries;
using TrainingHub.Shared.Scheduling.Application.Queries;

namespace TrainingHub.Shared.Scheduling.Application.IntegrationEventHandlers;

/// <summary>
/// Tells each participant who attends an occurrence that it has been moved.
/// </summary>
/// <remarks>
/// The notice writes both schedules and the category of the move, never its note, which may say
/// why a trainer could not come (ADR 0132). Who to tell and the training's title are read when the
/// notice is sent (ADR 0056), each participant in their own language, read beside their address
/// (ADR 0091). Delivery is at least once, so a send that fails halfway may write again to those
/// already told.
/// </remarks>
public sealed class NotifyParticipantsWhenTrainingOccurrenceRescheduledIntegrationEventHandler(
    IParticipantAccountQuery participantQuery,
    ITrainingTitleQuery titleQuery,
    ITrainerAccountQuery trainers,
    INotificationComposer composer,
    IEmailSender emailSender)
    : IIntegrationEventHandler<TrainingOccurrenceRescheduledIntegrationEvent>
{
    /// <inheritdoc />
    public string ConsumerName => "NotifyParticipantsOfReschedule";

    /// <summary>
    /// Runs the reaction to a delivered fact.
    /// </summary>
    /// <param name="integrationEvent">The fact, deserialized from its envelope.</param>
    /// <param name="cancellationToken">A token to cancel the asynchronous operation.</param>
    public async Task HandleAsync(TrainingOccurrenceRescheduledIntegrationEvent integrationEvent, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(integrationEvent);

        var participants = await participantQuery.GetForRescheduleAsync(
            integrationEvent.TrainingSessionId,
            integrationEvent.TrainingOccurrenceId,
            cancellationToken);

        if (participants.Count == 0)
        {
            return;
        }

        var title = await titleQuery.TitleOfAsync(integrationEvent.TrainingId, cancellationToken);
        var previous = new NoticeSchedule(integrationEvent.PreviousStartsAt, integrationEvent.PreviousEndsAt);
        var moved = new NoticeSchedule(integrationEvent.NewStartsAt, integrationEvent.NewEndsAt);

        var overlaps = await participantQuery.GetOverlappingCommitmentsAsync(
            integrationEvent.TrainingSessionId, integrationEvent.TrainingOccurrenceId,
            moved.StartsAt, moved.EndsAt, cancellationToken);
        var affected = overlaps.Participants.ToHashSet();
        if (overlaps.Trainers.Count != 0)
        {
            var accounts = await trainers.FindAccountIdsAsync(overlaps.Trainers, cancellationToken);
            affected.UnionWith(accounts.Values);
        }

        foreach (var participant in participants)
        {
            var notification = composer.OccurrenceRescheduled(
                participant.Language,
                participant.Addressee,
                title,
                previous,
                moved,
                integrationEvent.Reason,
                affected.Contains(participant.AccountId),
                overlaps.Travel.GetValueOrDefault(participant.AccountId),
                participant.MayDecline,
                participant.SeatHasAPrice);

            await emailSender.SendAsync(
                new EmailMessage(participant.EmailAddress, notification.Subject, notification.Body),
                cancellationToken);
        }
    }
}
