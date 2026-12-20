using TrainingHub.Shared.Application.IntegrationEvents;
using TrainingHub.Shared.Common;
using TrainingHub.Shared.Scheduling.Domain;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.TrainingSessionAggregate.DomainEvents;

namespace TrainingHub.Shared.Scheduling.Application.EventHandlers;

/// <summary>Stages only the identifiers needed to notify the participant after commit.</summary>
public sealed class PublishIntegrationEventWhenTrainerReplacementChangedDomainEventHandler(
    IIntegrationEventPublisher<ISchedulingUnitOfWork> publisher)
    : IDomainEventHandler<TrainerReplacementChangedDomainEvent>
{
    /// <inheritdoc />
    public async ValueTask Handle(TrainerReplacementChangedDomainEvent notification, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(notification);

        await publisher.PublishAsync(new TrainerReplacementChangedIntegrationEvent(
            notification.SessionId.Value, notification.TrainingId.Value,
            notification.ProposalId?.Value, notification.CandidateId?.Value, notification.OwnerId.Value,
            notification.RequestedBy?.Value, notification.Outcome.Name, notification.FirstSlot.StartsAt), cancellationToken);
    }
}
