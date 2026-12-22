using Microsoft.Extensions.Logging;
using TrainingHub.Shared.Application.IntegrationEvents;
using TrainingHub.Shared.Application.Notifications;
using TrainingHub.Shared.Application.Queries;
using TrainingHub.Shared.Scheduling.Application.Queries;

namespace TrainingHub.Shared.Scheduling.Application.IntegrationEventHandlers;

/// <summary>
/// Tells the responsible trainer which of their classes are booked in a room that was closed (ADR 0205).
/// </summary>
/// <remarks>
/// The closure is read again first: one lifted since, or whose classes of this session all moved, were
/// postponed, canceled or have begun, writes nothing. Participants hear nothing here, because nothing
/// changed for them yet.
/// </remarks>
public sealed class NotifyTrainerWhenRoomClosureAffectedSessionIntegrationEventHandler(
    IRoomClosureQuery closures,
    ITrainerAccountQuery trainers,
    INotificationComposer composer,
    IEmailSender emailSender,
    ILogger<NotifyTrainerWhenRoomClosureAffectedSessionIntegrationEventHandler> logger)
    : IIntegrationEventHandler<RoomClosureAffectedSessionIntegrationEvent>
{
    /// <inheritdoc />
    public string ConsumerName => "NotifyTrainerOfRoomClosure";

    /// <inheritdoc />
    public async Task HandleAsync(RoomClosureAffectedSessionIntegrationEvent integrationEvent, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(integrationEvent);

        var closure = await closures.GetByIdAsync(integrationEvent.RoomClosureId, cancellationToken);
        var classes = closure?.AffectedClasses
            .Where(affected => affected.TrainingSessionId == integrationEvent.TrainingSessionId).ToList() ?? [];
        if (closure is null || classes.Count == 0)
        {
            return;
        }

        if (await trainers.GetByTrainerIdAsync(integrationEvent.TrainerId, cancellationToken) is not { } trainer)
        {
            logger.LogWarning(
                "Session {TrainingSessionId} is booked in a closed room but trainer {TrainerId} has no account to notify.",
                integrationEvent.TrainingSessionId, integrationEvent.TrainerId);
            return;
        }

        var notice = composer.RoomClosedForTheTrainer(
            trainer.Language,
            $"{trainer.Firstname} {trainer.Lastname}",
            new RoomClosureNotice(classes[0].TrainingTitle, integrationEvent.TrainingSessionId, closure.FirstDay, closure.LastDay,
                classes.ConvertAll(affected => new ClassInClosedRoom(affected.RoomCode, affected.StartsAt))));
        await emailSender.SendAsync(new EmailMessage(trainer.EmailAddress, notice.Subject, notice.Body), cancellationToken);
    }
}
