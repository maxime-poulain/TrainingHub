using TrainingHub.Shared.Application.IntegrationEvents;
using TrainingHub.Shared.Common;
using TrainingHub.Shared.Scheduling.Domain;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.EnrollmentAggregate.DomainEvents;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.TrainingSessionAggregate;

namespace TrainingHub.Shared.Scheduling.Application.EventHandlers;

/// <summary>
/// Announces an early return outside the bounded context, in the transaction that gave the classes
/// back (ADR 0199).
/// </summary>
/// <param name="sessionRepository">Where the session this unit of work holds is read.</param>
/// <param name="publisher">Stages the fact in Scheduling's outbox.</param>
public sealed class PublishIntegrationEventWhenParticipantReturnedFromBreakDomainEventHandler(
    ITrainingSessionRepository sessionRepository,
    IIntegrationEventPublisher<ISchedulingUnitOfWork> publisher)
    : IDomainEventHandler<ParticipantReturnedFromBreakDomainEvent>
{
    /// <summary>
    /// Runs the reaction.
    /// </summary>
    /// <param name="notification">The event that was raised.</param>
    /// <param name="cancellationToken">A token to cancel the asynchronous operation.</param>
    /// <exception cref="InvalidOperationException">No published session holds the enrollment: no break can have changed.</exception>
    public async ValueTask Handle(ParticipantReturnedFromBreakDomainEvent notification, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(notification);

        if (await sessionRepository.GetPublishedAsync(notification.TrainingSessionId, cancellationToken) is not { } session)
        {
            throw new InvalidOperationException(
                $"A break changed in session {notification.TrainingSessionId.Value}, which is not published.");
        }

        var nextStart = session.Occurrences
            .Where(day => !day.AwaitsNewDate && notification.Break.RestoredOccurrences.Contains(day.Id))
            .Min(day => (DateTimeOffset?)day.Schedule.StartsAt);

        await publisher.PublishAsync(
            new ParticipantReturnedFromBreakIntegrationEvent(
                notification.EnrollmentId.Value,
                notification.TrainingSessionId.Value,
                session.TrainingId.Value,
                session.TrainerId.Value,
                notification.Participant.Value,
                notification.Break.RestoredOccurrences.Count,
                nextStart),
            cancellationToken);
    }
}
