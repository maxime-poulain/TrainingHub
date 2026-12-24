using TrainingHub.Shared.Common;
using TrainingHub.Shared.Scheduling.Application.Changes;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.MakeUpAggregate;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.TrainingSessionAggregate;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.TrainingSessionAggregate.DomainEvents;

namespace TrainingHub.Shared.Scheduling.Application.EventHandlers;

/// <summary>
/// Sends the requests a canceled session was to answer back to their trainer. A class that had ended can
/// still be attested, so its guests stay (ADR 0200).
/// </summary>
/// <param name="makeUps">Where the proposals and the bookings are found.</param>
/// <param name="sessions">Where the canceled session is found.</param>
public sealed class ReopenMakeUpsWhenTrainingSessionCanceledDomainEventHandler(
    IMakeUpRepository makeUps,
    ITrainingSessionRepository sessions)
    : IDomainEventHandler<TrainingSessionCanceledDomainEvent>
{
    /// <inheritdoc />
    public async ValueTask Handle(TrainingSessionCanceledDomainEvent notification, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(notification);

        var hosted = await makeUps.GetByHostSessionAsync(notification.TrainingSessionId, cancellationToken);
        if (hosted.Count == 0)
        {
            return;
        }

        var session = await sessions.GetCanceledAsync(notification.TrainingSessionId, cancellationToken)
                      ?? throw new InvalidOperationException(
                          $"The session {notification.TrainingSessionId.Value} is said to be canceled and is not.");
        var canceledAt = session.Cancellation!.CanceledAt;
        var ended = session.Occurrences
            .Where(day => !day.AwaitsNewDate && day.Schedule.EndsAt <= canceledAt)
            .Select(day => day.Id)
            .ToHashSet();
        MakeUpChange.Reopen(
            session, hosted.Where(makeUp => !ended.Contains(makeUp.Host!.TrainingOccurrenceId)), makeUps, sessions, canceledAt);
    }
}
