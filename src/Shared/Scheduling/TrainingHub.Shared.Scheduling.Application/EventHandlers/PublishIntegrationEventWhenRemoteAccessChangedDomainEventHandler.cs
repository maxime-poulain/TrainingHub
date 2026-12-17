using TrainingHub.Shared.Application.IntegrationEvents;
using TrainingHub.Shared.Common;
using TrainingHub.Shared.Scheduling.Domain;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.TrainingSessionAggregate.DomainEvents;

namespace TrainingHub.Shared.Scheduling.Application.EventHandlers;

/// <summary>
/// Announces a changed remote room outside the bounded context: translates the domain event into
/// <see cref="TrainingSessionRemoteAccessChangedIntegrationEvent"/> and stages it in Scheduling's
/// outbox.
/// </summary>
/// <remarks>
/// It asks for the publisher of Scheduling's unit of work, so the fact is written by the save that
/// changed the delivery and by no other (ADR 0132). The room itself stays out of the fact (ADR 0139).
/// </remarks>
public sealed class PublishIntegrationEventWhenRemoteAccessChangedDomainEventHandler(
    IIntegrationEventPublisher<ISchedulingUnitOfWork> publisher)
    : IDomainEventHandler<RemoteAccessChangedDomainEvent>
{
    /// <summary>
    /// Runs the reaction.
    /// </summary>
    /// <param name="notification">The event that was raised.</param>
    /// <param name="cancellationToken">A token to cancel the asynchronous operation.</param>
    public async ValueTask Handle(RemoteAccessChangedDomainEvent notification, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(notification);

        await publisher.PublishAsync(
            new TrainingSessionRemoteAccessChangedIntegrationEvent(
                notification.TrainingSessionId.Value,
                notification.TrainingId.Value),
            cancellationToken);
    }
}
