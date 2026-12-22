using TrainingHub.Shared.Common;
using TrainingHub.Shared.Scheduling.Application.Changes;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.EnrollmentAggregate.DomainEvents;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.MakeUpAggregate;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.TrainingSessionAggregate;

namespace TrainingHub.Shared.Scheduling.Application.EventHandlers;

/// <summary>
/// Closes what an enrollment still asks to make up, and gives its places back, in the save that ends it:
/// whoever no longer takes part has no class left to catch up on (ADR 0200).
/// </summary>
/// <param name="makeUps">Where the open make-ups are found.</param>
/// <param name="sessions">Where the sessions that kept a place are found.</param>
/// <param name="clock">The server clock.</param>
public sealed class CloseMakeUpsWhenEnrollmentEndedDomainEventHandler(
    IMakeUpRepository makeUps,
    ITrainingSessionRepository sessions,
    TimeProvider clock)
    : IDomainEventHandler<EnrollmentEndedDomainEvent>
{
    /// <inheritdoc />
    public async ValueTask Handle(EnrollmentEndedDomainEvent notification, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(notification);

        var open = await makeUps.GetOpenByEnrollmentAsync(notification.EnrollmentId, cancellationToken);
        await MakeUpChange.CloseAsync(open, makeUps, sessions, clock.GetUtcNow(), cancellationToken);
    }
}
