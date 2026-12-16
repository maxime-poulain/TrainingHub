using TrainingHub.Shared.Application.IntegrationEvents;
using TrainingHub.Shared.Common;
using TrainingHub.Shared.Scheduling.Domain;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.TrainingSessionAggregate.DomainEvents;

namespace TrainingHub.Shared.Scheduling.Application.EventHandlers;

/// <summary>
/// Announces a cancellation outside the bounded context: translates the domain event into
/// <see cref="TrainingSessionCanceledIntegrationEvent"/> and stages it in Scheduling's outbox.
/// </summary>
/// <remarks>
/// It asks for the publisher of Scheduling's unit of work, so the fact is written by the save that
/// canceled the session and by no other (ADR 0132). Staging it rather than writing to anyone in
/// place is what stops a participant from being told of a cancellation that then rolls back
/// (ADR 0002). Whether the system decided it is read from the cause, which is the system's or the
/// trainer's and never both.
/// </remarks>
public sealed class PublishIntegrationEventWhenTrainingSessionCanceledDomainEventHandler(
    IIntegrationEventPublisher<ISchedulingUnitOfWork> publisher)
    : IDomainEventHandler<TrainingSessionCanceledDomainEvent>
{
    /// <summary>
    /// Runs the reaction.
    /// </summary>
    /// <param name="notification">The event that was raised.</param>
    /// <param name="cancellationToken">A token to cancel the asynchronous operation.</param>
    public async ValueTask Handle(TrainingSessionCanceledDomainEvent notification, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(notification);

        await publisher.PublishAsync(
            new TrainingSessionCanceledIntegrationEvent(
                notification.TrainingSessionId.Value,
                notification.TrainingId.Value,
                notification.TrainerId.Value,
                notification.Cause.Name,
                !notification.Cause.IsTheTrainers,
                notification.FirstOccurrence.StartsAt),
            cancellationToken);
    }
}
