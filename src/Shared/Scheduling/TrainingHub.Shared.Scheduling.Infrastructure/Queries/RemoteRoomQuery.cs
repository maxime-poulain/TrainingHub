using Microsoft.EntityFrameworkCore;
using TrainingHub.Shared.Scheduling.Application.Queries;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.TrainingSessionAggregate;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.TrainingSessionAggregate.ValueObjects;
using TrainingHub.Shared.Scheduling.Infrastructure.ThirdParty.EfCore;

namespace TrainingHub.Shared.Scheduling.Infrastructure.Queries;

/// <inheritdoc />
/// <remarks>
/// The session is read whole, with its occurrences, and nothing is tracked: this runs in the scope
/// the delivery worker opened. The last occurrence's end is taken in memory, since the schedule is stored
/// as a moment no provider orders the same way.
/// </remarks>
public sealed class RemoteRoomQuery(SchedulingDbContext schedulingDbContext) : IRemoteRoomQuery
{
    /// <inheritdoc />
    public async Task<RemoteRoomDto?> GetByTrainingSessionIdAsync(Guid trainingSessionId, CancellationToken cancellationToken = default)
    {
        var id = TrainingSessionId.Create(trainingSessionId);

        var session = await schedulingDbContext.TrainingSessions
            .AsNoTracking()
            .SingleOrDefaultAsync(candidate => candidate.Id == id, cancellationToken)
            .ConfigureAwait(false);

        if (session?.Status != TrainingSessionStatus.Published
            || session.Delivery?.RemoteAccess is not { } room
            || session.Occurrences.Count == 0)
        {
            return null;
        }

        return new RemoteRoomDto(
            room.Url.AbsoluteUri,
            room.Instructions?.Value,
            session.Occurrences.Max(occurrence => occurrence.Schedule.EndsAt));
    }
}
