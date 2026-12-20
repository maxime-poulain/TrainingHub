using TrainingHub.Shared.Application.IntegrationEvents;
using TrainingHub.Shared.Common;
using TrainingHub.Shared.Scheduling.Domain;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.TrainingSessionAggregate.DomainEvents;

namespace TrainingHub.Shared.Scheduling.Application.EventHandlers;

/// <summary>
/// Announces a moved occurrence outside the bounded context: translates the domain event into
/// <see cref="TrainingOccurrenceRescheduledIntegrationEvent"/> and stages it in Scheduling's outbox.
/// </summary>
/// <remarks>
/// It asks for the publisher of Scheduling's unit of work, so the fact is written by the save that
/// moved the occurrence and by no other (ADR 0132), and a participant is never told of a move that then
/// rolls back (ADR 0002).
/// </remarks>
public sealed class PublishIntegrationEventWhenTrainingOccurrenceRescheduledDomainEventHandler(
    IIntegrationEventPublisher<ISchedulingUnitOfWork> publisher)
    : IDomainEventHandler<TrainingOccurrenceRescheduledDomainEvent>
{
    /// <summary>
    /// Runs the reaction.
    /// </summary>
    /// <param name="notification">The event that was raised.</param>
    /// <param name="cancellationToken">A token to cancel the asynchronous operation.</param>
    public async ValueTask Handle(TrainingOccurrenceRescheduledDomainEvent notification, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(notification);

        await publisher.PublishAsync(
            new TrainingOccurrenceRescheduledIntegrationEvent(
                notification.TrainingSessionId.Value,
                notification.TrainingId.Value,
                notification.TrainingOccurrenceId.Value,
                notification.PreviousSchedule.StartsAt,
                notification.PreviousSchedule.EndsAt,
                notification.NewSchedule.StartsAt,
                notification.NewSchedule.EndsAt,
                notification.Reason.Name),
            cancellationToken);
    }
}
