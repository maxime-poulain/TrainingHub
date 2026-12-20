using TrainingHub.Shared.Application.IntegrationEvents;
using TrainingHub.Shared.Common;
using TrainingHub.Shared.Scheduling.Domain;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.EnrollmentAggregate.DomainEvents;

namespace TrainingHub.Shared.Scheduling.Application.EventHandlers;

/// <summary>Stages only the identifiers needed to notify the participant after commit.</summary>
public sealed class PublishIntegrationEventWhenEnrollmentRefusedDomainEventHandler(
    IIntegrationEventPublisher<ISchedulingUnitOfWork> publisher)
    : IDomainEventHandler<EnrollmentRefusedDomainEvent>
{
    /// <inheritdoc />
    public async ValueTask Handle(EnrollmentRefusedDomainEvent notification, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(notification);

        await publisher.PublishAsync(new EnrollmentRefusedIntegrationEvent(
            notification.EnrollmentId.Value,
            notification.TrainingSessionId.Value,
            notification.TrainingId.Value,
            notification.TrainerId.Value,
            notification.Participant.Value), cancellationToken);
    }
}
