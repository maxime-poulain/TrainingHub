using Microsoft.EntityFrameworkCore;
using TrainingHub.Shared.Scheduling.Application.Queries;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.TrainingSessionAggregate;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.TrainingSessionAggregate.ValueObjects;
using TrainingHub.Shared.Scheduling.Infrastructure.ThirdParty.EfCore;

namespace TrainingHub.Shared.Scheduling.Infrastructure.Queries;

/// <inheritdoc />
/// <remarks>
/// The session is read whole, with its occurrences, and nothing is tracked: this runs in the scope
/// the delivery worker opened. The last scheduled end is the session's to say, in memory, since the
/// schedule is stored as a moment no provider orders the same way. While every occurrence awaits a
/// new date there is none, and nobody is told how to join a former slot (ADR 0186).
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
            || session.LastScheduledEnd is not { } lastScheduledEnd)
        {
            return null;
        }

        return new RemoteRoomDto(room.Url.AbsoluteUri, room.Instructions?.Value, lastScheduledEnd);
    }
}
