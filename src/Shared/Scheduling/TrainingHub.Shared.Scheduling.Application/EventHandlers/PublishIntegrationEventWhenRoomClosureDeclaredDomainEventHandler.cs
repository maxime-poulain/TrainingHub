using TrainingHub.Shared.Application.IntegrationEvents;
using TrainingHub.Shared.Common;
using TrainingHub.Shared.Scheduling.Domain;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.RoomClosureAggregate;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.RoomClosureAggregate.DomainEvents;

namespace TrainingHub.Shared.Scheduling.Application.EventHandlers;

/// <summary>
/// Stages one fact per session with a class booked in a room that just closed, so its trainer is told
/// (ADR 0132, ADR 0205).
/// </summary>
/// <remarks>
/// It runs inside the save that records the closure, under the locks of its rooms, so no booking can
/// slip in between this reading and the closure.
/// </remarks>
/// <param name="publisher">Where the facts are staged.</param>
/// <param name="closures">Where the affected sessions are found.</param>
/// <param name="clock">Tells the classes still to come from the ones already over.</param>
public sealed class PublishIntegrationEventWhenRoomClosureDeclaredDomainEventHandler(
    IIntegrationEventPublisher<ISchedulingUnitOfWork> publisher, IRoomClosureRepository closures, TimeProvider clock)
    : IDomainEventHandler<RoomClosureDeclaredDomainEvent>
{
    /// <inheritdoc />
    public async ValueTask Handle(RoomClosureDeclaredDomainEvent notification, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(notification);

        var affected = await closures.GetAffectedSessionsAsync(
            notification.Rooms, notification.Period, clock.GetUtcNow(), cancellationToken);
        foreach (var session in affected)
        {
            await publisher.PublishAsync(
                new RoomClosureAffectedSessionIntegrationEvent(
                    notification.RoomClosureId.Value, session.Id.Value, session.TrainingId.Value, session.TrainerId.Value),
                cancellationToken);
        }
    }
}
