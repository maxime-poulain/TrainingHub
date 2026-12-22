using TrainingHub.Shared.Common;
using TrainingHub.Shared.Scheduling.Application.Changes;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.EnrollmentAggregate;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.MakeUpAggregate;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.TrainingSessionAggregate;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.TrainingSessionAggregate.DomainEvents;

namespace TrainingHub.Shared.Scheduling.Application.EventHandlers;

/// <summary>
/// Asks the participants who make up a class again once it has moved, and gives their places back until
/// they answer (ADR 0200).
/// </summary>
/// <param name="makeUps">Where the proposals and the bookings are found.</param>
/// <param name="sessions">Where the session that moved the class is found.</param>
/// <param name="clock">The server clock.</param>
public sealed class MoveMakeUpsWhenTrainingOccurrenceRescheduledDomainEventHandler(
    IMakeUpRepository makeUps,
    ITrainingSessionRepository sessions,
    TimeProvider clock)
    : IDomainEventHandler<TrainingOccurrenceRescheduledDomainEvent>
{
    /// <inheritdoc />
    public async ValueTask Handle(TrainingOccurrenceRescheduledDomainEvent notification, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(notification);

        var hosted = (await makeUps.GetByHostSessionAsync(notification.TrainingSessionId, cancellationToken))
            .Where(makeUp => makeUp.Host!.TrainingOccurrenceId == notification.TrainingOccurrenceId)
            .ToList();
        if (hosted.Count == 0)
        {
            return;
        }

        var session = await sessions.GetEnrolledInAsync(notification.TrainingSessionId, cancellationToken)
                      ?? throw new InvalidOperationException(
                          $"The session {notification.TrainingSessionId.Value} moved a class and is not found.");
        var now = clock.GetUtcNow();
        foreach (var makeUp in hosted)
        {
            EnrollmentDomainService.MoveMakeUp(session, makeUp, now).Switch(
                () => makeUps.Update(makeUp),
                errors => throw MakeUpChange.Refused(errors));
        }

        sessions.Update(session);
    }
}
