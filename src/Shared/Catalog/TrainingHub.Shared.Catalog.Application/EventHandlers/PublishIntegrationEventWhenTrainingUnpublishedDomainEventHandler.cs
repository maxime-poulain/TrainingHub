using TrainingHub.Shared.Common;
using TrainingHub.Shared.Application.IntegrationEvents;
using TrainingHub.Shared.Catalog.Domain.Aggregates.TrainingAggregate.DomainEvents;

namespace TrainingHub.Shared.Catalog.Application.EventHandlers;

/// <summary>
/// Announces a training's return to a draft outside the bounded context: translates the domain event into
/// <see cref="TrainingUnpublishedIntegrationEvent"/> and stages it in the outbox.
/// </summary>
public sealed class PublishIntegrationEventWhenTrainingUnpublishedDomainEventHandler(IIntegrationEventPublisher<IUnitOfWork> publisher)
    : IDomainEventHandler<TrainingUnpublishedDomainEvent>
{
    /// <summary>
    /// Runs the reaction.
    /// </summary>
    /// <param name="notification">The event that was raised.</param>
    /// <param name="cancellationToken">A token to cancel the asynchronous operation.</param>
    public async ValueTask Handle(TrainingUnpublishedDomainEvent notification, CancellationToken cancellationToken) =>
        await publisher.PublishAsync(
            new TrainingUnpublishedIntegrationEvent(
                notification.TrainingId.Value,
                notification.TrainerId.Value),
            cancellationToken);
}
