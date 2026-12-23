using TrainingHub.Shared.Common;
using TrainingHub.Shared.Scheduling.Application.Changes;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.MakeUpAggregate;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.TrainingSessionAggregate;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.TrainingSessionAggregate.DomainEvents;

namespace TrainingHub.Shared.Scheduling.Application.EventHandlers;

/// <summary>
/// Sends the requests a canceled class was to answer back to their trainer, while its session goes on
/// (ADR 0200).
/// </summary>
/// <param name="makeUps">Where the proposals and the bookings are found.</param>
/// <param name="sessions">Where the session that gave the class is found.</param>
/// <param name="clock">The server clock.</param>
public sealed class ReopenMakeUpsWhenTrainingOccurrenceCanceledDomainEventHandler(
    IMakeUpRepository makeUps,
    ITrainingSessionRepository sessions,
    TimeProvider clock)
    : IDomainEventHandler<TrainingOccurrenceCanceledDomainEvent>
{
    /// <inheritdoc />
    public async ValueTask Handle(TrainingOccurrenceCanceledDomainEvent notification, CancellationToken cancellationToken)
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
