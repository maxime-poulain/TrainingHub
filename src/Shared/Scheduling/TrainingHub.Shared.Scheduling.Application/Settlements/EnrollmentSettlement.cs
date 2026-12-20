using TrainingHub.Shared.Scheduling.Application.Changes;
using TrainingHub.Shared.Scheduling.Domain;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.TrainerCalendarAggregate;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.TrainingSessionAggregate;

namespace TrainingHub.Shared.Scheduling.Application.Settlements;

/// <summary>
/// Holds the sessions whose enrollment has closed to their minimum of participants, once for both
/// stacks.
/// </summary>
/// <remarks>
/// <para>
/// Nobody asks for this: it is due when an enrollment period ends, so a worker each host runs calls
/// it on a timer (ADR 0121). It reads the clock once, asks the repository which sessions are due at
/// that instant, and lets <see cref="TrainingSessionPlanningDomainService.SettleEnrollment"/>
/// decide for each — cancel below the minimum, confirm otherwise — then commits the batch through
/// <see cref="ISchedulingUnitOfWork"/>, like the reactions to the Catalog's facts (ADR 0118).
/// </para>
/// <para>
/// Every session it reads leaves the due set, canceled or confirmed, so a batch never comes back.
/// Two hosts reading the same batch at once meet on the sessions' versions: one commits, the other
/// fails its save, and finds nothing left to do at its next poll.
/// </para>
/// </remarks>
/// <param name="sessionRepository">Where the due sessions are found and staged.</param>
/// <param name="calendarRepository">Where their trainers' calendars are found and staged.</param>
/// <param name="unitOfWork">The Scheduling context's own unit of work (ADR 0114).</param>
/// <param name="timeProvider">The clock, read once per batch (ADR 0113).</param>
public sealed class EnrollmentSettlement(
    ITrainingSessionRepository sessionRepository,
    ITrainerCalendarRepository calendarRepository,
    ISchedulingUnitOfWork unitOfWork,
    TimeProvider timeProvider)
{
    /// <summary>
    /// Settles one batch of the sessions due, and commits it.
    /// </summary>
    /// <param name="batchSize">How many sessions to settle at most.</param>
    /// <param name="cancellationToken">A token to cancel the batch.</param>
    /// <returns>The larger batch count, so a full batch on either queue triggers another poll.</returns>
    public async Task<int> SettleDueAsync(int batchSize, CancellationToken cancellationToken = default)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(batchSize);

        var now = timeProvider.GetUtcNow();
        var expired = await sessionRepository.GetWithExpiredOffersAsync(now, batchSize, cancellationToken);
        foreach (var session in expired)
        {
            session.ExpireOffers(now).Switch(
                () => sessionRepository.Update(session),
                _ => throw new InvalidOperationException("The session refused to expire its offers."));
        }

        if (expired.Count != 0)
        {
            await unitOfWork.SaveChangesAsync(cancellationToken);
        }

        var due = await sessionRepository.GetDueForEnrollmentSettlementAsync(now, batchSize, cancellationToken);

        await SessionDecisions.ApplyAsync(
            due,
            (session, calendar) => TrainingSessionPlanningDomainService.SettleEnrollment(session, calendar, now),
            sessionRepository,
            calendarRepository,
            unitOfWork,
            cancellationToken);

        return Math.Max(expired.Count, due.Count);
    }
}
