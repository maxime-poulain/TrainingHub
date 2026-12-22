using TrainingHub.Shared.Application.IntegrationEvents;
using TrainingHub.Shared.Common;
using TrainingHub.Shared.Scheduling.Domain;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.EnrollmentAggregate.DomainEvents;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.TrainingSessionAggregate;

namespace TrainingHub.Shared.Scheduling.Application.EventHandlers;

/// <summary>
/// Announces the answer to a request for a break outside the bounded context, in the transaction
/// that recorded it (ADR 0199).
/// </summary>
/// <param name="sessionRepository">Where the session this unit of work holds is read.</param>
/// <param name="publisher">Stages the fact in Scheduling's outbox.</param>
public sealed class PublishIntegrationEventWhenParticipationBreakDecidedDomainEventHandler(
    ITrainingSessionRepository sessionRepository,
    IIntegrationEventPublisher<ISchedulingUnitOfWork> publisher)
    : IDomainEventHandler<ParticipationBreakDecidedDomainEvent>
{
    /// <summary>
    /// Runs the reaction.
    /// </summary>
    /// <param name="notification">The event that was raised.</param>
    /// <param name="cancellationToken">A token to cancel the asynchronous operation.</param>
    /// <exception cref="InvalidOperationException">No published session holds the enrollment: no break can have changed.</exception>
    public async ValueTask Handle(ParticipationBreakDecidedDomainEvent notification, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(notification);

        if (await sessionRepository.GetPublishedAsync(notification.TrainingSessionId, cancellationToken) is not { } session)
        {
            throw new InvalidOperationException(
                $"A break changed in session {notification.TrainingSessionId.Value}, which is not published.");
        }

        await publisher.PublishAsync(
            new ParticipationBreakDecidedIntegrationEvent(
                notification.EnrollmentId.Value,
                notification.TrainingSessionId.Value,
                session.TrainingId.Value,
                notification.Participant.Value,
                notification.Break.Decision?.Approved == true,
                notification.Break.Occurrences.Count,
                notification.Break.Occurrences[0].StartsAt,
                notification.Break.ReturnOccurrence.StartsAt),
            cancellationToken);
    }
}
