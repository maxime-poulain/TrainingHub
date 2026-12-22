using TrainingHub.Shared.Application.IntegrationEvents;
using TrainingHub.Shared.Common;
using TrainingHub.Shared.Scheduling.Domain;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.EnrollmentAggregate.DomainEvents;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.TrainingSessionAggregate;

namespace TrainingHub.Shared.Scheduling.Application.EventHandlers;

/// <summary>
/// Announces a declined occurrence outside the bounded context, in the transaction that gave the
/// seat back (ADR 0196).
/// </summary>
/// <param name="sessionRepository">Where the session this unit of work holds is read.</param>
/// <param name="publisher">Stages the fact in Scheduling's outbox.</param>
public sealed class PublishIntegrationEventWhenParticipantDeclinedOccurrenceDomainEventHandler(
    ITrainingSessionRepository sessionRepository,
    IIntegrationEventPublisher<ISchedulingUnitOfWork> publisher)
    : IDomainEventHandler<ParticipantDeclinedOccurrenceDomainEvent>
{
    /// <summary>
    /// Runs the reaction.
    /// </summary>
    /// <param name="notification">The event that was raised.</param>
    /// <param name="cancellationToken">A token to cancel the asynchronous operation.</param>
    /// <exception cref="InvalidOperationException">No published session has the occurrence: no seat can have been given back.</exception>
    public async ValueTask Handle(ParticipantDeclinedOccurrenceDomainEvent notification, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(notification);

        var id = notification.Declined.TrainingOccurrenceId;
        var session = await sessionRepository.GetPublishedAsync(notification.TrainingSessionId, cancellationToken);
        if (session?.Occurrences.SingleOrDefault(day => day.Id == id) is not { } occurrence)
        {
            throw new InvalidOperationException($"Occurrence {id.Value} was declined and no published session has it.");
        }

        await publisher.PublishAsync(
            new ParticipantDeclinedOccurrenceIntegrationEvent(
                notification.EnrollmentId.Value,
                notification.TrainingSessionId.Value,
                id.Value,
                session.TrainingId.Value,
                session.TrainerId.Value,
                notification.Participant.Value,
                occurrence.Schedule.StartsAt,
                occurrence.Schedule.EndsAt),
            cancellationToken);
    }
}
