using TrainingHub.Shared.Application.IntegrationEvents;
using TrainingHub.Shared.Common;
using TrainingHub.Shared.Scheduling.Domain;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.EnrollmentAggregate.DomainEvents;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.TrainingSessionAggregate;

namespace TrainingHub.Shared.Scheduling.Application.EventHandlers;

/// <summary>
/// Announces a participant giving their seat back outside the bounded context: translates the domain event into
/// <see cref="ParticipantWithdrewIntegrationEvent"/> and stages it in Scheduling's outbox.
/// </summary>
/// <remarks>
/// It asks for the publisher of Scheduling's unit of work, so the fact is written by the save that
/// changed the seat and by no other (ADR 0132), and nobody is told of a change that then rolls back
/// (ADR 0002). The session's side of the fact is read as the change left it (ADR 0136).
/// </remarks>
public sealed class PublishIntegrationEventWhenParticipantWithdrewDomainEventHandler(
    ITrainingSessionRepository sessionRepository,
    IIntegrationEventPublisher<ISchedulingUnitOfWork> publisher)
    : IDomainEventHandler<ParticipantWithdrewDomainEvent>
{
    /// <summary>
    /// Runs the reaction.
    /// </summary>
    /// <param name="notification">The event that was raised.</param>
    /// <param name="cancellationToken">A token to cancel the asynchronous operation.</param>
    public async ValueTask Handle(ParticipantWithdrewDomainEvent notification, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(notification);

        var change = await SeatChange.ReadAsync(
            sessionRepository, notification.TrainingSessionId, notification.Seat, cancellationToken);

        await publisher.PublishAsync(change.Of(notification), cancellationToken);
    }
}
