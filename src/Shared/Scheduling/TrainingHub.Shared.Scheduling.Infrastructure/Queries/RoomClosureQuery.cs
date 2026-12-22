using Microsoft.EntityFrameworkCore;
using TrainingHub.Shared.Application.Accounts;
using TrainingHub.Shared.Application.Queries;
using TrainingHub.Shared.Common.Pagination;
using TrainingHub.Shared.Infrastructure.Pagination;
using TrainingHub.Shared.Scheduling.Application.Dtos.RoomClosures;
using TrainingHub.Shared.Scheduling.Application.Queries;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.RoomClosureAggregate;
using TrainingHub.Shared.Scheduling.Infrastructure.ThirdParty.EfCore;

namespace TrainingHub.Shared.Scheduling.Infrastructure.Queries;

/// <summary>Reads room closures with their authors and the classes still booked in their rooms (ADR 0205).</summary>
public sealed class RoomClosureQuery(
    SchedulingDbContext context, ITrainingTitleQuery titles, IAccountNameStore names, TimeProvider clock) : IRoomClosureQuery
{
    /// <inheritdoc />
    public async Task<PagedResult<RoomClosureDto>> GetPageAsync(PageRequest paging, CancellationToken cancellationToken = default)
    {
        var page = await context.RoomClosures.AsNoTracking()
            .OrderByDescending(closure => closure.Period.EndsAt).ThenBy(closure => closure.Id)
            .ToPagedResultAsync(paging, cancellationToken).ConfigureAwait(false);
        var described = await DescribeAsync(page.Items, cancellationToken).ConfigureAwait(false);

        return page.Map(closure => described[closure.Id.Value]);
    }

    /// <inheritdoc />
    public async Task<RoomClosureDto?> GetByIdAsync(Guid roomClosureId, CancellationToken cancellationToken = default)
    {
        var id = RoomClosureId.Create(roomClosureId);
        var closure = await context.RoomClosures.AsNoTracking()
            .FirstOrDefaultAsync(candidate => candidate.Id == id, cancellationToken).ConfigureAwait(false);

        return closure is null
            ? null
            : (await DescribeAsync([closure], cancellationToken).ConfigureAwait(false))[roomClosureId];
    }

    private async Task<Dictionary<Guid, RoomClosureDto>> DescribeAsync(
        IReadOnlyList<RoomClosure> closures, CancellationToken cancellationToken)
    {
        if (closures.Count == 0)
        {
            return [];
        }

        var now = clock.GetUtcNow();
        var inForce = closures.Where(closure => closure.LiftedAt is null && closure.Period.EndsAt > now).ToList();
        var classes = await AffectedAsync(inForce, now, cancellationToken).ConfigureAwait(false);
        var people = await names.FindManyAsync(
            [.. closures.SelectMany(closure => new[] { closure.DeclaredBy.Value, closure.LiftedBy?.Value }).OfType<Guid>().Distinct()],
            cancellationToken).ConfigureAwait(false);

        return closures.ToDictionary(closure => closure.Id.Value, closure => new RoomClosureDto
        {
            Id = closure.Id.Value,
            Rooms = [.. closure.Rooms.Codes.Select(room => room.Value)],
            FirstDay = closure.Period.FirstDay,
            LastDay = closure.Period.LastDay,
            Reason = closure.Reason.Value,
            DeclaredBy = NameOf(closure.DeclaredBy.Value),
            DeclaredAt = closure.DeclaredAt,
            LiftedBy = closure.LiftedBy is { } lifter ? NameOf(lifter.Value) : null,
            LiftedAt = closure.LiftedAt,
            InForce = inForce.Contains(closure),
            AffectedClasses = !inForce.Contains(closure)
                ? []
                :
                [
                    .. classes.Where(affected => affected.StartsAt < closure.Period.EndsAt && affected.EndsAt > closure.Period.StartsAt
                        && closure.Rooms.Codes.Any(room => room.Value == affected.RoomCode))
                ]
        });

        string? NameOf(Guid account)
            => people.GetValueOrDefault(account) is { } name ? $"{name.Firstname} {name.Lastname}" : null;
    }

    // One reading for the whole page: every class in any of its rooms, over the span of its closures.
    private async Task<List<AffectedClassDto>> AffectedAsync(
        List<RoomClosure> inForce, DateTimeOffset now, CancellationToken cancellationToken)
    {
        if (inForce.Count == 0)
        {
            return [];
        }

        var rooms = inForce.SelectMany(closure => closure.Rooms.Codes).Select(room => room.Value).Distinct().ToList();
        var rows = await RoomBookings.StillToStart(context, rooms,
                inForce.Min(closure => closure.Period.StartsAt), inForce.Max(closure => closure.Period.EndsAt), now)
            .OrderBy(booking => booking.Day.Schedule.StartsAt).ThenBy(booking => booking.Day.Id)
            .Select(booking => new
            {
                SessionId = booking.Session.Id,
                OccurrenceId = booking.Day.Id,
                booking.Session.TrainingId,
                booking.Room,
                booking.Day.Schedule.StartsAt,
                booking.Day.Schedule.EndsAt
            })
            .ToListAsync(cancellationToken).ConfigureAwait(false);
        var trainings = await titles.FindTitlesAsync(
            [.. rows.Select(row => row.TrainingId.Value).Distinct()], cancellationToken).ConfigureAwait(false);

        return rows.ConvertAll(row => new AffectedClassDto
        {
            TrainingSessionId = row.SessionId.Value,
            TrainingOccurrenceId = row.OccurrenceId.Value,
            TrainingId = row.TrainingId.Value,
            TrainingTitle = trainings.GetValueOrDefault(row.TrainingId.Value),
            RoomCode = row.Room!,
            StartsAt = row.StartsAt,
            EndsAt = row.EndsAt
        });
    }
}
