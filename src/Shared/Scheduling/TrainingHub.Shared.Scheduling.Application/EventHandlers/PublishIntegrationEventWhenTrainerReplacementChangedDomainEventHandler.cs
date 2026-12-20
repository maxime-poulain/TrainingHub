using TrainingHub.Shared.Application.IntegrationEvents;
using TrainingHub.Shared.Common;
using TrainingHub.Shared.Scheduling.Domain;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.TrainingSessionAggregate.DomainEvents;

namespace TrainingHub.Shared.Scheduling.Application.EventHandlers;

/// <summary>Keep private arrangements separate from the notice for a missed class.</summary>
public sealed class PublishIntegrationEventWhenTrainerReplacementChangedDomainEventHandler(
    IIntegrationEventPublisher<ISchedulingUnitOfWork> publisher)
    : IDomainEventHandler<TrainerReplacementChangedDomainEvent>
{
    /// <inheritdoc />
    public async ValueTask Handle(TrainerReplacementChangedDomainEvent notification, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(notification);

        if (notification.Outcome.Name == "Postponed" && notification.TrainingOccurrenceId is { } occurrence)
        {
            await publisher.PublishAsync(new TrainingOccurrencePostponedIntegrationEvent(
                notification.SessionId.Value, occurrence.Value, notification.TrainingId.Value,
                notification.FirstSlot.StartsAt), cancellationToken);
        }

        await publisher.PublishAsync(new TrainerReplacementChangedIntegrationEvent(
            notification.SessionId.Value, notification.TrainingId.Value,
            notification.ProposalId?.Value, notification.CandidateId?.Value, notification.OwnerId.Value,
            notification.RequestedBy?.Value, notification.Outcome.Name, notification.FirstSlot.StartsAt), cancellationToken);
    }
}
