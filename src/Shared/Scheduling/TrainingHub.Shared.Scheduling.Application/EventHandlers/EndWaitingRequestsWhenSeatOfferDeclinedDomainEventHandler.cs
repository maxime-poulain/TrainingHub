using TrainingHub.Shared.Common;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.EnrollmentAggregate;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.TrainingSessionAggregate;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.TrainingSessionAggregate.DomainEvents;

namespace TrainingHub.Shared.Scheduling.Application.EventHandlers;

/// <summary>
/// Ends every other request of a member for a training, in the save that records the seat they declined or left
/// without an answer (WAI-16).
/// </summary>
/// <remarks>
/// The session that held the seat raises the event whoever notices the refusal, so no road forgets the requests made
/// elsewhere (ADR 0213). The sessions changed are written in the same save, and the version of each settles a race
/// with a worker, an acceptance or another request there.
/// </remarks>
public sealed class EndWaitingRequestsWhenSeatOfferDeclinedDomainEventHandler(
    ITrainingSessionRepository sessions,
    TimeProvider clock)
    : IDomainEventHandler<SeatOfferDeclinedDomainEvent>
{
    /// <inheritdoc />
    public async ValueTask Handle(SeatOfferDeclinedDomainEvent notification, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(notification);

        var others = await sessions.GetOthersWaitedForAsync(notification.TrainingSessionId, notification.Refusal.Member, cancellationToken);
        EnrollmentDomainService.EndRequests(others, notification.Refusal, clock.GetUtcNow()).Switch(
            () =>
            {
                foreach (var session in others)
                {
                    sessions.Update(session);
                }
            },
            _ => throw new InvalidOperationException("A request outlived the seat its member declined."));
    }
}
