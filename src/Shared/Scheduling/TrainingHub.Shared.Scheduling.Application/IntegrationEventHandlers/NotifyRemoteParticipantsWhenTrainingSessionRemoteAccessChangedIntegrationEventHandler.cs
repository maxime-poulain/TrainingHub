using TrainingHub.Shared.Application.IntegrationEvents;
using TrainingHub.Shared.Application.Notifications;
using TrainingHub.Shared.Application.Queries;
using TrainingHub.Shared.Scheduling.Application.Queries;

namespace TrainingHub.Shared.Scheduling.Application.IntegrationEventHandlers;

/// <summary>
/// Tells every participant in a session's remote room that the room changed, with the address and
/// instructions now in force (ADR 0139).
/// </summary>
/// <remarks>
/// <para>
/// Only the confirmed participants who follow at least one occurrence remotely (ADR 0142): a participant
/// in the room every occurrence has no use for it. Each is written to in their own language, at the
/// address read beside it (ADR 0091).
/// </para>
/// <para>
/// The room is read when the notice is sent, not taken from the fact, so two changes made close
/// together both announce the room in force. Once the session's last occurrence has ended, or once the
/// session is no longer published, nobody has to join, and nothing is sent.
/// </para>
/// </remarks>
public sealed class NotifyRemoteParticipantsWhenTrainingSessionRemoteAccessChangedIntegrationEventHandler(
    IRemoteRoomQuery roomQuery,
    IParticipantAccountQuery participantQuery,
    ITrainingTitleQuery titleQuery,
    INotificationComposer composer,
    IEmailSender emailSender,
    TimeProvider timeProvider)
    : IIntegrationEventHandler<TrainingSessionRemoteAccessChangedIntegrationEvent>
{
    /// <inheritdoc />
    public string ConsumerName => "NotifyRemoteParticipantsOfRoomChange";

    /// <summary>
    /// Runs the reaction to a delivered fact.
    /// </summary>
    /// <param name="integrationEvent">The fact, deserialized from its envelope.</param>
    /// <param name="cancellationToken">A token to cancel the asynchronous operation.</param>
    public async Task HandleAsync(TrainingSessionRemoteAccessChangedIntegrationEvent integrationEvent, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(integrationEvent);

        var room = await roomQuery.GetByTrainingSessionIdAsync(integrationEvent.TrainingSessionId, cancellationToken);

        if (room is null || room.EndsAt <= timeProvider.GetUtcNow())
        {
            return;
        }

        var participants = await participantQuery.GetRemoteByTrainingSessionIdAsync(
            integrationEvent.TrainingSessionId,
            cancellationToken);

        if (participants.Count == 0)
        {
            return;
        }

        var title = await titleQuery.TitleOfAsync(integrationEvent.TrainingId, cancellationToken);
        var notice = new AccessNotice(null, null, null, null, null, room.Url, room.Instructions);

        foreach (var participant in participants)
        {
            var notification = composer.RemoteRoomChanged(participant.Language, participant.Addressee, title, notice);

            await emailSender.SendAsync(
                new EmailMessage(participant.EmailAddress, notification.Subject, notification.Body),
                cancellationToken);
        }
    }
}
