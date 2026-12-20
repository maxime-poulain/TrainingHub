using TrainingHub.Shared.Common;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.TrainerCalendarAggregate;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.TrainingSessionAggregate;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.TrainingSessionAggregate.DomainEvents;

namespace TrainingHub.Shared.Scheduling.Application.EventHandlers;

/// <summary>Free the calendar of an uncovered appointment in the transaction recording the missed start.</summary>
public sealed class ReleaseCalendarWhenTrainerReplacementChangedDomainEventHandler(
    ITrainingSessionRepository sessions, ITrainerCalendarRepository calendars)
    : IDomainEventHandler<TrainerReplacementChangedDomainEvent>
{
    /// <inheritdoc />
    public async ValueTask Handle(TrainerReplacementChangedDomainEvent notification, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(notification);

        // A manual postponement already released the assigned trainer in the planning operation.
        if (notification.CalendarToRelease is not { } trainer
            || await sessions.GetPublishedAsync(notification.SessionId, cancellationToken) is not { } session
            || await calendars.GetByTrainerIdAsync(trainer, cancellationToken) is not { } calendar)
        {
            return;
        }

        TrainingSessionPlanningDomainService.ReleasePostponed(session, calendar, notification).Switch(
            () => calendars.Update(calendar),
            _ => throw new InvalidOperationException("The postponed appointment does not match the trainer's calendar."));
    }
}
