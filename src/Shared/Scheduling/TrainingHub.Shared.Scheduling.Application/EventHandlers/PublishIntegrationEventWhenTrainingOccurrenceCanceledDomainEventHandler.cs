using TrainingHub.Shared.Application.IntegrationEvents;
using TrainingHub.Shared.Common;
using TrainingHub.Shared.Scheduling.Domain;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.TrainingSessionAggregate.DomainEvents;

namespace TrainingHub.Shared.Scheduling.Application.EventHandlers;

/// <summary>
/// Announces a canceled occurrence outside the bounded context, in the save that called it off
/// (ADR 0194).
/// </summary>
public sealed class PublishIntegrationEventWhenTrainingOccurrenceCanceledDomainEventHandler(
    IIntegrationEventPublisher<ISchedulingUnitOfWork> publisher)
    : IDomainEventHandler<TrainingOccurrenceCanceledDomainEvent>
{
    /// <inheritdoc />
    public async ValueTask Handle(TrainingOccurrenceCanceledDomainEvent notification, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(notification);

        await publisher.PublishAsync(
            new TrainingOccurrenceCanceledIntegrationEvent(
                notification.TrainingSessionId.Value,
                notification.TrainingOccurrenceId.Value,
                notification.TrainingId.Value,
                notification.TrainerId.Value,
                notification.AssignedTrainerId.Value,
                notification.Cause.Name,
                notification.Schedule.StartsAt,
                notification.EndedReturnId is not null),
            cancellationToken);
    }
}
