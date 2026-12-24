using TrainingHub.Shared.Common;
using TrainingHub.Shared.Scheduling.Application.Changes;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.AttendanceSheetAggregate.DomainEvents;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.MakeUpAggregate;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.TrainingSessionAggregate;

namespace TrainingHub.Shared.Scheduling.Application.EventHandlers;

/// <summary>
/// Sends the requests a class was to answer back to their trainer once it is declared not given: nobody
/// caught up there (ADR 0200).
/// </summary>
/// <param name="makeUps">Where the bookings are found.</param>
/// <param name="sessions">Where the session that gave the class is found.</param>
/// <param name="clock">The server clock.</param>
public sealed class ReopenMakeUpsWhenOccurrenceNotGivenDomainEventHandler(
    IMakeUpRepository makeUps,
    ITrainingSessionRepository sessions,
    TimeProvider clock)
    : IDomainEventHandler<OccurrenceNotGivenDomainEvent>
{
    /// <inheritdoc />
    public async ValueTask Handle(OccurrenceNotGivenDomainEvent notification, CancellationToken cancellationToken)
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
                          $"The session {notification.TrainingSessionId.Value} lost a class and is not found.");
        MakeUpChange.Reopen(session, hosted, makeUps, sessions, clock.GetUtcNow());
    }
}
