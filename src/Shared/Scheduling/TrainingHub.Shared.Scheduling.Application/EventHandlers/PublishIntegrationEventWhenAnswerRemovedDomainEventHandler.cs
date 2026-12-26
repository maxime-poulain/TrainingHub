using TrainingHub.Shared.Application.IntegrationEvents;
using TrainingHub.Shared.Common;
using TrainingHub.Shared.Scheduling.Domain;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.RemovedAnswerAggregate.DomainEvents;

namespace TrainingHub.Shared.Scheduling.Application.EventHandlers;

/// <summary>Stages the removal of an answer, so that its author is warned after the commit.</summary>
public sealed class PublishIntegrationEventWhenAnswerRemovedDomainEventHandler(
    IIntegrationEventPublisher<ISchedulingUnitOfWork> publisher)
    : IDomainEventHandler<AnswerRemovedDomainEvent>
{
    /// <inheritdoc />
    public async ValueTask Handle(AnswerRemovedDomainEvent notification, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(notification);

        await publisher.PublishAsync(new AnswerRemovedIntegrationEvent(notification.RemovedAnswerId.Value), cancellationToken);
    }
}
