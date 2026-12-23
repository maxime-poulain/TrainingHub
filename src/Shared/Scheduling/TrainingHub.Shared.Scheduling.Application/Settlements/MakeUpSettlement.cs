using TrainingHub.Shared.Scheduling.Application.Changes;
using TrainingHub.Shared.Scheduling.Domain;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.EnrollmentAggregate;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.MakeUpAggregate;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.TrainingSessionAggregate;

namespace TrainingHub.Shared.Scheduling.Application.Settlements;

/// <summary>
/// Gives back the places held for make-up classes nobody confirmed in time, once for both stacks
/// (ADR 0211).
/// </summary>
/// <remarks>
/// Each host session is settled in a scope and a save of its own. A confirmation, an enrollment or
/// another host that changed it first makes that save alone fail on its version, and the next poll
/// finds what is still due there.
/// </remarks>
/// <param name="makeUps">Where the lapsed proposals are found and staged.</param>
/// <param name="sessions">Where the sessions that hold the places are found and staged.</param>
/// <param name="unitOfWork">The Scheduling context's own unit of work (ADR 0114).</param>
/// <param name="clock">The clock, read once per session (ADR 0113).</param>
public sealed class MakeUpSettlement(
    IMakeUpRepository makeUps,
    ITrainingSessionRepository sessions,
    ISchedulingUnitOfWork unitOfWork,
    TimeProvider clock)
{
    /// <summary>Finds the sessions that hold a place nobody confirmed in time.</summary>
    /// <param name="cancellationToken">A token to cancel the read.</param>
    /// <returns>The sessions, each once.</returns>
    public Task<IReadOnlyList<TrainingSessionId>> FindDueAsync(CancellationToken cancellationToken = default)
        => makeUps.GetHostsOfLapsedProposalsAsync(clock.GetUtcNow(), cancellationToken);

    /// <summary>Gives back every lapsed place of one session, and commits it.</summary>
    /// <param name="hostSessionId">The session.</param>
    /// <param name="cancellationToken">A token to cancel the save.</param>
    /// <returns>A task that completes once the places are given back.</returns>
    public async Task SettleAsync(TrainingSessionId hostSessionId, CancellationToken cancellationToken = default)
    {
        var now = clock.GetUtcNow();
        var lapsed = (await makeUps.GetByHostSessionAsync(hostSessionId, cancellationToken))
            .Where(makeUp => makeUp.Status.HasLapsed(makeUp.ConfirmBy, now))
            .ToList();
        if (lapsed.Count == 0)
        {
            return;
        }

        // A place held keeps its session. A proposal made before places were held did not (ADR 0211), so its session
        // may have been discarded since, and nothing is given back there.
        var host = await sessions.GetEnrolledInAsync(hostSessionId, cancellationToken);
        if (host is null && lapsed.Exists(makeUp => makeUp.Seat is not null))
        {
            throw new InvalidOperationException($"The session {hostSessionId.Value} holds a place and is not found.");
        }

        foreach (var makeUp in lapsed)
        {
            EnrollmentDomainService.LapseMakeUp(host, makeUp, now).Switch(
                () => makeUps.Update(makeUp),
                errors => throw MakeUpChange.Refused(errors));
        }

        if (host is not null)
        {
            sessions.Update(host);
        }

        await unitOfWork.SaveChangesAsync(cancellationToken);
    }
}
