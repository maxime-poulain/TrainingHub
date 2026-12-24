using TrainingHub.Shared.Application.Queries;
using TrainingHub.Shared.Scheduling.Domain;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.EnrollmentAggregate;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.TrainingSessionAggregate;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.TrainingSessionAggregate.DomainEvents;

namespace TrainingHub.Shared.Scheduling.Application.Settlements;

/// <summary>
/// Offers the seats of a session, in the ten days before it opens to everybody, to the members who waited for
/// another session of the training, once for both stacks (ADR 0213).
/// </summary>
/// <remarks>
/// <para>
/// Nobody asks for this: it is due with time, and again whenever a held seat is given back or left unanswered.
/// <see cref="EnrollmentDomainService.OfferPrioritySeatsAsync"/> decides who is next.
/// </para>
/// <para>
/// Each session has a scope and a save of its own, which writes the session and every session whose request an offer
/// used up. An acceptance, an enrollment elsewhere, an erasure or another host that changed one of them first makes
/// that save alone fail on its version, and the next poll starts again.
/// </para>
/// </remarks>
/// <param name="sessions">Where the sessions are found and staged.</param>
/// <param name="enrollments">Whether a member holds a seat in the session or was refused there.</param>
/// <param name="verification">Whether a member proved their address.</param>
/// <param name="trainers">Which trainer a member also is.</param>
/// <param name="unitOfWork">The Scheduling context's own unit of work (ADR 0114).</param>
/// <param name="clock">The clock, read once per session (ADR 0113).</param>
public sealed class WaitingPrioritySettlement(
    ITrainingSessionRepository sessions,
    IEnrollmentRepository enrollments,
    IParticipantVerification verification,
    ITrainerIdentityQuery trainers,
    ISchedulingUnitOfWork unitOfWork,
    TimeProvider clock)
{
    /// <summary>Finds the sessions that open soon and that somebody with a priority could be served in.</summary>
    /// <param name="cancellationToken">A token to cancel the read.</param>
    /// <returns>The sessions, the earliest opening first.</returns>
    public Task<IReadOnlyList<TrainingSessionId>> FindDueAsync(CancellationToken cancellationToken = default)
        => sessions.GetOpeningToWaitingMembersAsync(clock.GetUtcNow(), cancellationToken);

    /// <summary>Offers the free seats of one session to the members next in order, and commits it.</summary>
    /// <param name="id">The session.</param>
    /// <param name="cancellationToken">A token to cancel the save.</param>
    /// <returns>A task that completes once the seats are held. Nothing is saved when nobody is offered one.</returns>
    public async Task SettleAsync(TrainingSessionId id, CancellationToken cancellationToken = default)
    {
        var now = clock.GetUtcNow();
        if (await sessions.GetPublishedAsync(id, cancellationToken) is not { } session)
        {
            return;
        }

        var others = await sessions.GetOthersWaitedForAsync(id, null, cancellationToken);
        // An offer may remove the request it uses up, so who waited where is read before.
        var waiting = others.ToDictionary(other => other, other => other.WaitingEntries.Select(entry => entry.Member).ToHashSet());
        var offerResult = await EnrollmentDomainService.OfferPrioritySeatsAsync(
            session, others, verification, enrollments, TrainerOfAsync, now, cancellationToken);
        offerResult.Switch(() => { }, _ => throw new InvalidOperationException("The session refused a seat it had to offer."));
        var served = session.DomainEvents.OfType<SeatOfferedDomainEvent>().Select(offer => offer.Member).ToHashSet();
        if (served.Count == 0)
        {
            return;
        }

        foreach (var changed in others.Where(other => waiting[other].Overlaps(served)).Append(session))
        {
            sessions.Update(changed);
        }

        await unitOfWork.SaveChangesAsync(cancellationToken);
    }

    private async Task<TrainerId?> TrainerOfAsync(UserId member, CancellationToken cancellationToken)
        => await trainers.GetByUserIdAsync(member.Value, cancellationToken) is { } trainer ? TrainerId.Create(trainer.TrainerId) : null;
}
