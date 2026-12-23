using TrainingHub.Shared.Common;
using TrainingHub.Shared.Application.IntegrationEvents;
using TrainingHub.Shared.Scheduling.Domain;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.EnrollmentAggregate;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.MakeUpAggregate.DomainEvents;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.TrainingSessionAggregate;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.TrainingSessionAggregate.ValueObjects;

namespace TrainingHub.Shared.Scheduling.Application.EventHandlers;

/// <summary>
/// Stages the fact the notices of a make-up wait on, with the save that changed it (ADR 0132, ADR 0200).
/// </summary>
/// <param name="publisher">Where the fact is staged.</param>
/// <param name="enrollments">Where the participant is found.</param>
/// <param name="sessions">Where the trainer who answers is found.</param>
public sealed class PublishIntegrationEventWhenMakeUpChangedDomainEventHandler(
    IIntegrationEventPublisher<ISchedulingUnitOfWork> publisher,
    IEnrollmentRepository enrollments,
    ITrainingSessionRepository sessions)
    : IDomainEventHandler<MakeUpChangedDomainEvent>
{
    /// <inheritdoc />
    public async ValueTask Handle(MakeUpChangedDomainEvent notification, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(notification);

        // The host session's trainer answers. A request that names no class goes to the trainer who gives
        // the training now, who may not be the one of the missed class.
        var given = await sessions.GetByTrainingIdAsync(notification.TrainingId, cancellationToken);
        var answering = given.SingleOrDefault(session => session.Id == notification.Host?.TrainingSessionId)
                        ?? given.FirstOrDefault(session => session.Status == TrainingSessionStatus.Published)
                        ?? given.FirstOrDefault(session => session.Id == notification.MissedSessionId);
        if (answering is null
            || await enrollments.GetByIdAsync(notification.EnrollmentId, cancellationToken) is not { } enrollment)
        {
            return;
        }

        await publisher.PublishAsync(
            new MakeUpChangedIntegrationEvent(
                notification.MakeUpId.Value,
                notification.EnrollmentId.Value,
                notification.TrainingId.Value,
                enrollment.Participant.Value,
                answering.TrainerId.Value,
                notification.Step.Name,
                notification.Dates.MissedStart,
                notification.Host?.StartsAt,
                notification.Dates.ConfirmBy,
                notification.Dates.ClosesAt,
                notification.Seat?.Name),
            cancellationToken);
    }
}
