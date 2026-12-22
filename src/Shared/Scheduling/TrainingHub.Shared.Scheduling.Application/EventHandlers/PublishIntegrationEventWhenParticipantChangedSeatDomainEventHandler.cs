using TrainingHub.Shared.Application.IntegrationEvents;
using TrainingHub.Shared.Common;
using TrainingHub.Shared.Scheduling.Domain;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.EnrollmentAggregate.DomainEvents;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.TrainingSessionAggregate;

namespace TrainingHub.Shared.Scheduling.Application.EventHandlers;

/// <summary>
/// Announces a participant changing seat for one occurrence outside the bounded context: translates
/// the domain event into <see cref="ParticipantChangedSeatIntegrationEvent"/> and stages it in
/// Scheduling's outbox.
/// </summary>
/// <remarks>
/// It asks for the publisher of Scheduling's unit of work, so the fact is written by the save that
/// changed the seat and by no other (ADR 0132), and nobody is told of a change that then rolls back
/// (ADR 0002). The session's side of the fact — its training, its trainer, when the occurrence takes
/// place and how full the room is on it — is read from the session this unit of work holds, so the
/// count is the one the change produced (ADR 0143).
/// </remarks>
public sealed class PublishIntegrationEventWhenParticipantChangedSeatDomainEventHandler(
    ITrainingSessionRepository sessionRepository,
    IIntegrationEventPublisher<ISchedulingUnitOfWork> publisher)
    : IDomainEventHandler<ParticipantChangedSeatDomainEvent>
{
    /// <summary>
    /// Runs the reaction.
    /// </summary>
    /// <param name="notification">The event that was raised.</param>
    /// <param name="cancellationToken">A token to cancel the asynchronous operation.</param>
    /// <exception cref="InvalidOperationException">
    /// The session is not published, has no such occurrence or has no room: a seat cannot have
    /// changed in it.
    /// </exception>
    public async ValueTask Handle(ParticipantChangedSeatDomainEvent notification, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(notification);

        var change = notification.Change;
        var session = await sessionRepository.GetPublishedAsync(notification.TrainingSessionId, cancellationToken);
        var occurrence = session?.Occurrences.SingleOrDefault(candidate => candidate.Id == change.TrainingOccurrenceId);

        if (session is null || occurrence is null || session.Delivery?.At(occurrence.ReplacementVenue).OnsiteCapacity is not { } room)
        {
            throw new InvalidOperationException(
                $"A seat changed for occurrence {change.TrainingOccurrenceId.Value} of session "
                + $"{notification.TrainingSessionId.Value}, which is not a published session with that occurrence and a room.");
        }

        await publisher.PublishAsync(
            new ParticipantChangedSeatIntegrationEvent(
                notification.EnrollmentId.Value,
                notification.TrainingSessionId.Value,
                change.TrainingOccurrenceId.Value,
                session.TrainingId.Value,
                session.TrainerId.Value,
                notification.Participant.Value,
                change.PreviousSeat.Name,
                change.NewSeat.Name,
                occurrence.Occupancy.Onsite,
                room.Seats,
                occurrence.Schedule.StartsAt,
                occurrence.Schedule.EndsAt,
                change.ChangedAt),
            cancellationToken);
    }
}
