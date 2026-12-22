using TrainingHub.Shared.Common;
using TrainingHub.Shared.Scheduling.Application.Changes;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.AttendanceSheetAggregate.DomainEvents;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.MakeUpAggregate;

namespace TrainingHub.Shared.Scheduling.Application.EventHandlers;

/// <summary>
/// Sends the requests a class was to answer back to their trainer once it is declared not given: nobody
/// caught up there (ADR 0200).
/// </summary>
/// <param name="makeUps">Where the bookings are found.</param>
/// <param name="clock">The server clock.</param>
public sealed class ReopenMakeUpsWhenOccurrenceNotGivenDomainEventHandler(IMakeUpRepository makeUps, TimeProvider clock)
    : IDomainEventHandler<OccurrenceNotGivenDomainEvent>
{
    /// <inheritdoc />
    public async ValueTask Handle(OccurrenceNotGivenDomainEvent notification, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(notification);

        var hosted = await makeUps.GetByHostSessionAsync(notification.TrainingSessionId, cancellationToken);
        MakeUpChange.Reopen(
            hosted.Where(makeUp => makeUp.Host!.TrainingOccurrenceId == notification.TrainingOccurrenceId), makeUps, clock.GetUtcNow());
    }
}
