using TrainingHub.Shared.Application.IntegrationEvents;
using TrainingHub.Shared.Common;
using TrainingHub.Shared.Scheduling.Domain;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.TrainingSessionAggregate.DomainEvents;

namespace TrainingHub.Shared.Scheduling.Application.EventHandlers;

/// <summary>Stages the completion in the transaction that settles the session.</summary>
public sealed class PublishIntegrationEventWhenTrainingSessionCompletedDomainEventHandler(
    IIntegrationEventPublisher<ISchedulingUnitOfWork> publisher)
    : IDomainEventHandler<TrainingSessionCompletedDomainEvent>
{
    /// <inheritdoc />
    public async ValueTask Handle(TrainingSessionCompletedDomainEvent notification, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(notification);

        await publisher.PublishAsync(
            new TrainingSessionCompletedIntegrationEvent(notification.TrainingSessionId.Value),
            cancellationToken);
    }
}
