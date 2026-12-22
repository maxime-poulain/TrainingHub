using TrainingHub.Shared.Application.IntegrationEvents;
using TrainingHub.Shared.Common;
using TrainingHub.Shared.Scheduling.Domain;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.TrainingSessionAggregate.DomainEvents;

namespace TrainingHub.Shared.Scheduling.Application.EventHandlers;

/// <summary>
/// Announces a change of venue outside the bounded context, in the save that confirmed it (ADR 0195).
/// </summary>
public sealed class PublishIntegrationEventWhenTrainingOccurrenceVenueChangedDomainEventHandler(
    IIntegrationEventPublisher<ISchedulingUnitOfWork> publisher)
    : IDomainEventHandler<TrainingOccurrenceVenueChangedDomainEvent>
{
    /// <inheritdoc />
    public async ValueTask Handle(TrainingOccurrenceVenueChangedDomainEvent notification, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(notification);

        await publisher.PublishAsync(
            new TrainingOccurrenceVenueChangedIntegrationEvent(
                notification.TrainingSessionId.Value,
                notification.TrainingOccurrenceId.Value,
                notification.TrainingId.Value,
                notification.TrainerId.Value,
                notification.AssignedTrainerId.Value,
                notification.Change.ChangedAt),
            cancellationToken);
    }
}
