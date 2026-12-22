using TrainingHub.Shared.Application.IntegrationEvents;
using TrainingHub.Shared.Scheduling.Domain;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.EnrollmentAggregate;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.TrainingSessionAggregate;

namespace TrainingHub.Shared.Scheduling.Application.Reminders;

/// <summary>The current holders due their first and only invitation for this schedule.</summary>
public interface IReconfirmationInvitations
{
    /// <summary>Returns a bounded batch for one save.</summary>
    Task<IReadOnlyList<(Enrollment Enrollment, TrainingSession Session)>> GetDueAsync(
        DateTimeOffset now, int count, CancellationToken cancellationToken);
}

/// <summary>Stages one fact per holder and revision. The enrollment's version settles competing polls.</summary>
public sealed class ReconfirmationInvitations(
    IReconfirmationInvitations invitations,
    IIntegrationEventPublisher<ISchedulingUnitOfWork> publisher,
    ISchedulingUnitOfWork unitOfWork,
    TimeProvider timeProvider)
{
    /// <summary>Marks and stages one batch atomically.</summary>
    public async Task<int> StageDueAsync(int count, CancellationToken cancellationToken)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(count);

        var now = timeProvider.GetUtcNow();
        var due = await invitations.GetDueAsync(now, count, cancellationToken);
        foreach (var (enrollment, session) in due)
        {
            // An interrupted start lives in rescheduling history. Settle that row as waived
            // so that it cannot displace another invitation on every pass.
            var result = enrollment.InviteToReconfirm(session.FirstScheduleId);
            result.Switch(() => { }, _ => throw new InvalidOperationException("The selected invitation was already settled."));
            if (!session.Occurrences.Any(day => !day.NeedsReplacement && day.InterruptedStart <= now))
            {
                await publisher.PublishAsync(
                    new EnrollmentReconfirmationDueIntegrationEvent(enrollment.Id.Value, session.FirstScheduleId.Value),
                    cancellationToken);
            }
        }

        if (due.Count > 0)
        {
            await unitOfWork.SaveChangesAsync(cancellationToken);
        }

        return due.Count;
    }
}
