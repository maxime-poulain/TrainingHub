using TrainingHub.Shared.Common;
using TrainingHub.Shared.Scheduling.Application.Changes;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.MakeUpAggregate;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.TrainingSessionAggregate.DomainEvents;

namespace TrainingHub.Shared.Scheduling.Application.EventHandlers;

/// <summary>
/// Sends the requests a canceled class was to answer back to their trainer, while its session goes on
/// (ADR 0200).
/// </summary>
/// <param name="makeUps">Where the proposals and the bookings are found.</param>
/// <param name="clock">The server clock.</param>
public sealed class ReopenMakeUpsWhenTrainingOccurrenceCanceledDomainEventHandler(IMakeUpRepository makeUps, TimeProvider clock)
    : IDomainEventHandler<TrainingOccurrenceCanceledDomainEvent>
{
    /// <inheritdoc />
    public async ValueTask Handle(TrainingOccurrenceCanceledDomainEvent notification, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(notification);

        var hosted = await makeUps.GetByHostSessionAsync(notification.TrainingSessionId, cancellationToken);
        MakeUpChange.Reopen(
            hosted.Where(makeUp => makeUp.Host!.TrainingOccurrenceId == notification.TrainingOccurrenceId), makeUps, clock.GetUtcNow());
    }
}
