using TrainingHub.Shared.Common;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.EnrollmentAggregate;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.EnrollmentAggregate.DomainEvents;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.TrainingSessionAggregate;

namespace TrainingHub.Shared.Scheduling.Application.EventHandlers;

/// <summary>Ends the priority of a member in a training, in the save that gives them a seat in it (WAI-14).</summary>
/// <remarks>
/// Every road to a seat raises the same event, so none forgets the requests made elsewhere (ADR 0213). A seat held
/// for them before another opening is free again. No email says so, and the worker offers it to the next member.
/// The sessions changed are written with the enrollment, so a worker that served this member meanwhile makes one
/// of the two saves fail on its version.
/// </remarks>
public sealed class EndWaitingPriorityWhenParticipantEnrolledDomainEventHandler(
    ITrainingSessionRepository sessions,
    TimeProvider clock)
    : IDomainEventHandler<ParticipantEnrolledDomainEvent>
{
    /// <inheritdoc />
    public async ValueTask Handle(ParticipantEnrolledDomainEvent notification, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(notification);

        var others = await sessions.GetOthersWaitedForAsync(notification.TrainingSessionId, notification.Participant, cancellationToken);
        EnrollmentDomainService.EndPriority(others, notification.Participant, clock.GetUtcNow()).Switch(
            () =>
            {
                foreach (var session in others)
                {
                    sessions.Update(session);
                }
            },
            _ => throw new InvalidOperationException("A priority outlived the seat it was for."));
    }
}
