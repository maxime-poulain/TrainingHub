using Microsoft.EntityFrameworkCore;
using TrainingHub.Shared.Application.Accounts;
using TrainingHub.Shared.Application.Queries;
using TrainingHub.Shared.Common.Pagination;
using TrainingHub.Shared.Infrastructure.Pagination;
using TrainingHub.Shared.Scheduling.Application.Dtos.MakeUps;
using TrainingHub.Shared.Scheduling.Application.Projections;
using TrainingHub.Shared.Scheduling.Application.Queries;
using TrainingHub.Shared.Scheduling.Domain;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.EnrollmentAggregate;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.EnrollmentAggregate.ValueObjects;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.MakeUpAggregate;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.MakeUpAggregate.ValueObjects;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.TrainingSessionAggregate;
using TrainingHub.Shared.Scheduling.Infrastructure.ThirdParty.EfCore;

namespace TrainingHub.Shared.Scheduling.Infrastructure.Queries;

/// <summary>Reads make-ups beside the classes and the sheets that say what became of them (ADR 0200).</summary>
public sealed class MakeUpQuery(
    SchedulingDbContext context, ITrainingTitleQuery titles, IAccountNameStore names, TimeProvider clock) : IMakeUpQuery
{
    /// <inheritdoc />
    public async Task<IReadOnlyList<MakeUpDto>> GetByEnrollmentAsync(
        Guid enrollmentId, DateTimeOffset now, CancellationToken cancellationToken)
    {
        var id = EnrollmentId.Create(enrollmentId);
        var makeUps = await context.MakeUps.AsNoTracking()
            .Where(makeUp => makeUp.EnrollmentId == id)
            .OrderBy(makeUp => makeUp.RequestedAt).ThenBy(makeUp => makeUp.Id)
            .ToListAsync(cancellationToken).ConfigureAwait(false);
        if (makeUps.Count == 0)
        {
            return [];
        }

        var status = await context.Enrollments.AsNoTracking().Where(enrollment => enrollment.Id == id)
            .Select(enrollment => enrollment.Status).SingleAsync(cancellationToken).ConfigureAwait(false);
        var hosts = await SessionsAsync(makeUps, cancellationToken).ConfigureAwait(false);
        List<TrainingOccurrenceId> days = [.. makeUps.Select(makeUp => makeUp.Host?.TrainingOccurrenceId).OfType<TrainingOccurrenceId>().Distinct()];
        var sheets = await context.AttendanceSheets.AsNoTracking()
            .Where(sheet => days.Contains(sheet.TrainingOccurrenceId))
            .ToDictionaryAsync(sheet => sheet.TrainingOccurrenceId, cancellationToken).ConfigureAwait(false);

        return makeUps.ConvertAll(makeUp => makeUp.Host is { } host
            ? makeUp.ToDto(status, hosts.GetValueOrDefault(host.TrainingSessionId), sheets.GetValueOrDefault(host.TrainingOccurrenceId), now)
            : makeUp.ToDto(status, null, null, now));
    }

    /// <inheritdoc />
    public async Task<PagedResult<MakeUpClassDto>?> GetClassesAsync(
        ICurrentUserService caller, Guid enrollmentId, Guid trainingOccurrenceId, PageRequest paging, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(caller);
        ArgumentNullException.ThrowIfNull(paging);

        var now = clock.GetUtcNow();
        var id = EnrollmentId.Create(enrollmentId);
        var missedId = TrainingOccurrenceId.Create(trainingOccurrenceId);
        var participant = UserId.Create(caller.UserId);
        var missed = await (from enrollment in context.VisibleEnrollments(now).AsNoTracking()
                            where enrollment.Id == id && enrollment.Participant == participant
                            join session in context.TrainingSessions on enrollment.TrainingSessionId equals session.Id
                            from day in session.Occurrences
                            where day.Id == missedId
                            select new { SessionId = session.Id, session.TrainingId, day.Schedule.StartsAt })
            .SingleOrDefaultAsync(cancellationToken).ConfigureAwait(false);
        if (missed is null)
        {
            return null;
        }

        var until = missed.StartsAt + MakeUp.Window;
        var page = await (from session in Appointments.Published(context)
                          where session.TrainingId == missed.TrainingId && session.Id != missed.SessionId
                              && !context.Enrollments.Any(seat => seat.TrainingSessionId == session.Id
                                  && seat.Participant == participant && seat.Status == EnrollmentStatus.Confirmed)
                          from day in session.Occurrences
                          where !day.NeedsReplacement && day.PostponedAt == null
                              && day.Schedule.StartsAt > now && day.Schedule.StartsAt <= until
                          select new { SessionId = session.Id, session.Delivery, Day = day })
            .OrderBy(item => item.Day.Schedule.StartsAt).ThenBy(item => item.Day.Id)
            .ToPagedResultAsync(item => item, paging, cancellationToken).ConfigureAwait(false);

        return page.Map(item => item.Day.ToClassDto(item.SessionId, item.Delivery));
    }

    /// <inheritdoc />
    public async Task<PagedResult<MakeUpRequestDto>> GetForTrainerAsync(
        ICurrentUserService caller, PageRequest paging, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(caller);
        ArgumentNullException.ThrowIfNull(paging);

        var now = clock.GetUtcNow();
        var trainer = TrainerId.Create(caller.TrainerId);
        var openSince = now - MakeUp.Window;
        var page = await context.MakeUps.AsNoTracking()
            .Where(makeUp => Appointments.Published(context).Any(session => session.TrainerId == trainer && session.TrainingId == makeUp.TrainingId)
                && (((makeUp.Status == MakeUpStatus.Requested || makeUp.Status == MakeUpStatus.Proposed) && makeUp.MissedStart > openSince)
                    || (makeUp.Status == MakeUpStatus.Booked && makeUp.Host!.StartsAt > now)))
            .OrderBy(makeUp => makeUp.RequestedAt).ThenBy(makeUp => makeUp.Id)
            .ToPagedResultAsync(makeUp => makeUp, paging, cancellationToken).ConfigureAwait(false);
        if (page.Items.Count == 0)
        {
            return page.Map(makeUp => makeUp.ToRequestDto(null, null, now));
        }

        var sessions = await SessionsAsync(page.Items, cancellationToken, withMissed: true).ConfigureAwait(false);
        List<EnrollmentId> ids = [.. page.Items.Select(makeUp => makeUp.EnrollmentId).Distinct()];
        var participants = await context.Enrollments.AsNoTracking().Where(enrollment => ids.Contains(enrollment.Id))
            .Select(enrollment => new { enrollment.Id, enrollment.Participant })
            .ToDictionaryAsync(row => row.Id, row => row.Participant.Value, cancellationToken).ConfigureAwait(false);
        var people = await names.FindManyAsync([.. participants.Values.Distinct()], cancellationToken).ConfigureAwait(false);
        var trainings = await titles.FindTitlesAsync(
            [.. page.Items.Select(makeUp => makeUp.TrainingId.Value).Distinct()], cancellationToken).ConfigureAwait(false);

        return page.Map(makeUp =>
        {
            var name = participants.TryGetValue(makeUp.EnrollmentId, out var account) ? people.GetValueOrDefault(account) : null;
            var host = makeUp.Host is { } named ? sessions.GetValueOrDefault(named.TrainingSessionId) : null;
            return makeUp.ToRequestDto(sessions.GetValueOrDefault(makeUp.MissedSessionId), host, now) with
            {
                TrainingTitle = trainings.GetValueOrDefault(makeUp.TrainingId.Value),
                Firstname = name?.Firstname,
                Lastname = name?.Lastname
            };
        });
    }

    private async Task<Dictionary<TrainingSessionId, TrainingSession>> SessionsAsync(
        IReadOnlyList<MakeUp> makeUps, CancellationToken cancellationToken, bool withMissed = false)
    {
        List<TrainingSessionId> ids =
        [
            .. makeUps.Select(makeUp => makeUp.Host?.TrainingSessionId).OfType<TrainingSessionId>()
                .Concat(withMissed ? makeUps.Select(makeUp => makeUp.MissedSessionId) : []).Distinct()
        ];

        return await context.TrainingSessions.AsNoTracking().Where(session => ids.Contains(session.Id))
            .ToDictionaryAsync(session => session.Id, cancellationToken).ConfigureAwait(false);
    }
}
