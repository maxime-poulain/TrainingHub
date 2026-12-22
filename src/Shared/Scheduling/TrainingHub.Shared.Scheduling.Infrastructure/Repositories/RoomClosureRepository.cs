using Microsoft.EntityFrameworkCore;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.RoomClosureAggregate;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.RoomClosureAggregate.ValueObjects;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.TrainingSessionAggregate;
using TrainingHub.Shared.Scheduling.Infrastructure.Queries;
using TrainingHub.Shared.Scheduling.Infrastructure.ThirdParty.EfCore;

namespace TrainingHub.Shared.Scheduling.Infrastructure.Repositories;

/// <summary>
/// Reads and writes room closures through EF Core.
/// </summary>
public sealed class RoomClosureRepository(SchedulingDbContext schedulingDbContext) : IRoomClosureRepository
{
    /// <inheritdoc />
    public async Task<RoomClosure?> GetByIdAsync(RoomClosureId id, CancellationToken cancellationToken = default)
        => await schedulingDbContext.RoomClosures
            .FirstOrDefaultAsync(closure => closure.Id == id, cancellationToken)
            .ConfigureAwait(false);

    /// <inheritdoc />
    public async Task<IReadOnlyList<TrainingSession>> GetAffectedSessionsAsync(
        ClosedRooms rooms, ClosurePeriod period, DateTimeOffset now, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(rooms);
        ArgumentNullException.ThrowIfNull(period);

        var codes = rooms.Codes.Select(room => room.Value).ToList();
        var affected = RoomBookings.StillToStart(schedulingDbContext, codes, period.StartsAt, period.EndsAt, now)
            .Select(booking => booking.Session.Id);

        return await schedulingDbContext.TrainingSessions
            .AsNoTracking()
            .Where(session => affected.Contains(session.Id))
            .OrderBy(session => session.Id)
            .ToListAsync(cancellationToken)
            .ConfigureAwait(false);
    }

    /// <inheritdoc />
    public void Add(RoomClosure closure) => schedulingDbContext.RoomClosures.Add(closure);

    /// <inheritdoc />
    public void Update(RoomClosure closure) => schedulingDbContext.MarkRootAsChanged(closure);
}
