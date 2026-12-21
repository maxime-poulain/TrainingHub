using TrainingHub.Shared.Application.IntegrationEvents;
using TrainingHub.Shared.Common;
using TrainingHub.Shared.Scheduling.Domain;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.EnrollmentAggregate;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.EnrollmentAggregate.DomainEvents;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.TrainingSessionAggregate;

namespace TrainingHub.Shared.Scheduling.Application.EventHandlers;

/// <summary>Stage a separate delivery for each trainer affected by the departure.</summary>
public sealed class PublishIntegrationEventWhenParticipantLeftDomainEventHandler(
    IEnrollmentRepository enrollmentRepository,
    ITrainingSessionRepository sessionRepository,
    IIntegrationEventPublisher<ISchedulingUnitOfWork> publisher)
    : IDomainEventHandler<ParticipantLeftDomainEvent>
{
    /// <summary>
    /// Runs the reaction.
    /// </summary>
    /// <param name="notification">The event that was raised.</param>
    /// <param name="cancellationToken">A token to cancel the asynchronous operation.</param>
    public async ValueTask Handle(ParticipantLeftDomainEvent notification, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(notification);

        var enrollment = await enrollmentRepository.GetByIdAsync(notification.EnrollmentId, cancellationToken);
        var leftAt = enrollment?.LeftAt ?? throw new InvalidOperationException("The departure must be recorded before publication.");
        var session = await sessionRepository.GetPublishedAsync(notification.TrainingSessionId, cancellationToken)
                      ?? throw new InvalidOperationException("The session must be published during departure.");
        var trainers = session.Occurrences
            .Where(day => day.NeedsReplacement || day.Schedule.EndsAt > leftAt)
            .Select(day => day.ReplacementTrainerId ?? session.TrainerId)
            .Distinct();

        foreach (var trainer in trainers)
        {
            await publisher.PublishAsync(new ParticipantLeftIntegrationEvent(
                notification.EnrollmentId.Value, session.Id.Value, session.TrainingId.Value,
                trainer.Value, notification.Participant.Value, leftAt), cancellationToken);
        }
    }
}
