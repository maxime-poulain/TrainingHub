using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage;
using TrainingHub.Shared.Common.Pagination;
using TrainingHub.Shared.Infrastructure.Pagination;
using TrainingHub.Shared.Scheduling.Application.Projections;
using TrainingHub.Shared.Scheduling.Domain;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.RoomClosureAggregate.ValueObjects;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.TrainingSessionAggregate;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.TrainingSessionAggregate.ValueObjects;
using TrainingHub.Shared.Scheduling.Infrastructure.Offer;
using TrainingHub.Shared.Scheduling.Infrastructure.Queries;
using TrainingHub.Shared.Scheduling.Infrastructure.ThirdParty.EfCore;

namespace TrainingHub.Shared.Scheduling.Infrastructure.Repositories;

/// <summary>
/// Reads and writes training sessions through EF Core.
/// </summary>
public sealed class TrainingSessionRepository(SchedulingDbContext schedulingDbContext) : ITrainingSessionRepository
{
    /// <inheritdoc />
    public Task<ICommitmentLock> LockCommitmentsAsync(UserId member, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(member);

        return LockAsync($"Scheduling.Commitments.{member.Value:D}", cancellationToken);
    }

    /// <inheritdoc />
    public Task<ICommitmentLock> LockRoomAsync(RoomCode room, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(room);
        return LockAsync($"Scheduling.Room.{room.Value}", cancellationToken);
    }

    private async Task<ICommitmentLock> LockAsync(string resource, CancellationToken cancellationToken)
    {
        // Publication, rescheduling and accepting cover acquire the account first, then the room.
        // Only the outer owner commits. SQL Server releases both locks at that same instant.
        var transaction = schedulingDbContext.Database.CurrentTransaction is null
            ? await schedulingDbContext.Database.BeginTransactionAsync(cancellationToken)
            : null;
        try
        {
            // SQLite already holds a write transaction. On SQL Server an account can have no
            // enrollment row yet, so both roles lock the same logical resource before reading.
            if (schedulingDbContext.Database.IsSqlServer())
            {
                await schedulingDbContext.Database.ExecuteSqlAsync(
                    $"""
                    DECLARE @outcome int;
                    EXEC @outcome = sys.sp_getapplock @Resource = {resource},
                        @LockMode = 'Exclusive', @LockOwner = 'Transaction';
                    IF @outcome < 0 THROW 51000, 'Could not lock the calendar.', 1;
                    """, cancellationToken);
            }

            return new CommitmentLock(transaction);
        }
        catch
        {
            if (transaction is not null)
            {
                await transaction.DisposeAsync();
            }

            throw;
        }
    }

    private sealed class CommitmentLock(IDbContextTransaction? transaction) : ICommitmentLock
    {
        public Task CommitAsync(CancellationToken cancellationToken) => transaction?.CommitAsync(cancellationToken) ?? Task.CompletedTask;

        public ValueTask DisposeAsync() => transaction?.DisposeAsync() ?? ValueTask.CompletedTask;
    }

    /// <inheritdoc />
    public async Task<IReadOnlyList<OccurrenceSchedule>> GetRoomBookingsAsync(RoomCode room, TrainingSessionId exceptSession,
        DateTimeOffset from, DateTimeOffset until, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(room);
        return await RoomBookings.All(schedulingDbContext)
            .Where(booking => booking.Session.Id != exceptSession && booking.Room == room.Value
                && booking.Day.Schedule.StartsAt < until && booking.Day.Schedule.EndsAt > from)
            .Select(booking => booking.Day.Schedule)
            .ToListAsync(cancellationToken);
    }

    /// <inheritdoc />
    public async Task<IReadOnlyList<ClosurePeriod>> GetRoomClosuresAsync(RoomCode room,
        DateTimeOffset from, DateTimeOffset until, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(room);
        var closures = await schedulingDbContext.RoomClosures.AsNoTracking()
            .Where(closure => closure.LiftedAt == null && closure.Period.StartsAt < until && closure.Period.EndsAt > from)
            .ToListAsync(cancellationToken);

        return [.. closures.Where(closure => closure.Rooms.Codes.Contains(room)).Select(closure => closure.Period)];
    }

    /// <inheritdoc />
    public async Task<IReadOnlyList<MemberAppointment>> GetAppointmentsAsync(
        UserId member, TrainerId? trainer, TrainingSessionId? exceptSession, CancellationToken cancellationToken = default)
    {
        var sessions = Appointments.Published(schedulingDbContext);
        if (exceptSession is not null)
        {
            sessions = sessions.Where(session => session.Id != exceptSession);
        }

        var seats = Appointments.Confirmed(schedulingDbContext).Where(seat => seat.Participant == member);
        var attendance = await Appointments.AttendanceAsync(sessions, seats, cancellationToken);
        attendance.AddRange(await Appointments.GuestAttendanceAsync(
            Appointments.Guests(schedulingDbContext).Where(guest => guest.Enrollment.Participant == member), cancellationToken));
        var appointments = attendance.ConvertAll(row => row.Appointment);
        if (trainer is not null)
        {
            var teaching = await Appointments.TeachingAsync(sessions, trainer, cancellationToken);
            appointments.AddRange(teaching.Select(row => row.Appointment));
        }

        return appointments;
    }

    /// <inheritdoc />
    public async Task<IReadOnlyList<OccurrenceSchedule>> GetCommitmentsAsync(
        UserId member, TrainerId? trainer, TrainingSessionId exceptSession, CancellationToken cancellationToken = default)
    {
        var enrollments = await Appointments.Confirmed(schedulingDbContext)
            .Where(enrollment => enrollment.Participant == member && enrollment.TrainingSessionId != exceptSession)
            .ToListAsync(cancellationToken)
            .ConfigureAwait(false);
        var attended = enrollments.ConvertAll(enrollment => enrollment.TrainingSessionId);
        var days = await schedulingDbContext.TrainingSessions.AsNoTracking()
            .Where(session => session.Status == TrainingSessionStatus.Published && session.Id != exceptSession)
            .SelectMany(session => session.Occurrences, (session, day) => new { Session = session, Day = day })
            .Select(item => new
            {
                item.Day.Id,
                SessionId = item.Session.Id,
                item.Day.PostponedAt,
                item.Day.Schedule,
                Teaches = trainer != null
                    && (item.Day.ReplacementTrainerId == trainer
                        || (item.Day.ReplacementTrainerId == null && item.Session.TrainerId == trainer))
            })
            .Where(item => item.PostponedAt == null && (item.Teaches || attended.Contains(item.SessionId)))
            .ToListAsync(cancellationToken)
            .ConfigureAwait(false);

        // A class booked to make up another holds their time as any other does (ADR 0200).
        var booked = await Appointments.Guests(schedulingDbContext)
            .Where(guest => guest.Enrollment.Participant == member && guest.Day.PostponedAt == null)
            .Select(guest => guest.Day.Schedule)
            .ToListAsync(cancellationToken)
            .ConfigureAwait(false);

        // A class the member declined no longer holds their time (ADR 0196).
        return [.. booked, .. days.Where(day => day.Teaches
                || enrollments.Exists(enrollment => enrollment.TrainingSessionId == day.SessionId && !enrollment.HasDeclined(day.Id)))
            .Select(day => day.Schedule)];
    }

    /// <summary>
    /// Finds a session by identifier, or <see langword="null"/> when there is none.
    /// </summary>
    /// <remarks>
    /// The occurrences come with it without being asked for: the model includes them in every read
    /// of a session, so no caller can hold an aggregate that is missing the part its rules need.
    /// </remarks>
    public async Task<TrainingSession?> GetByIdAsync(
        TrainingSessionId id,
        CancellationToken cancellationToken = default)
    {
        return await schedulingDbContext.TrainingSessions
            .FirstOrDefaultAsync(session => session.Id == id, cancellationToken)
            .ConfigureAwait(false);
    }

    /// <inheritdoc />
    public async Task<IReadOnlyList<TrainingSession>> GetReplacementDutiesAsync(
        TrainerId trainer, DateTimeOffset now, CancellationToken cancellationToken = default)
        => await schedulingDbContext.TrainingSessions
            .Where(session => session.Status == TrainingSessionStatus.Published
                && (session.Replacements.Any(item => item.CandidateId == trainer
                        && (item.Outcome == TrainerReplacement.Pending || item.Outcome == TrainerReplacement.ReturnRequested))
                    || session.Occurrences.Any(item => item.ReplacementTrainerId == trainer && item.Schedule.StartsAt > now)))
            .ToListAsync(cancellationToken)
            .ConfigureAwait(false);

    /// <inheritdoc />
    public async Task<IReadOnlyList<TrainingSession>> GetWithDueReplacementsAsync(
        DateTimeOffset now, int count, CancellationToken cancellationToken = default)
        => await schedulingDbContext.TrainingSessions
            .Where(session => session.Status == TrainingSessionStatus.Published
                && (session.Replacements.Any(item => item.ExpiresAt <= now
                        && (item.Outcome == TrainerReplacement.Pending || item.Outcome == TrainerReplacement.ReturnRequested))
                    || session.Occurrences.Any(item => item.NeedsReplacement && item.PostponedAt == null
                        // A class both held and awaiting cover was stored before ADR 0214, and is repaired at once.
                        && (item.Schedule.StartsAt <= now || item.ReplacementTrainerId != null))))
            .OrderBy(session => session.Id).Take(count).ToListAsync(cancellationToken);

    /// <inheritdoc />
    public async Task<TrainingSession?> GetCanceledAsync(
        TrainingSessionId id,
        CancellationToken cancellationToken = default)
    {
        // By identifier in the query, by status in memory: the session found is the one this unit of
        // work tracks, canceled already while its row still reads published.
        var session = await schedulingDbContext.TrainingSessions
            .FirstOrDefaultAsync(candidate => candidate.Id == id, cancellationToken)
            .ConfigureAwait(false);

        return session?.Status == TrainingSessionStatus.Canceled ? session : null;
    }

    /// <inheritdoc />
    public async Task<TrainingSession?> GetPublishedAsync(
        TrainingSessionId id,
        CancellationToken cancellationToken = default)
    {
        return await schedulingDbContext.TrainingSessions
            .FirstOrDefaultAsync(
                session => session.Id == id && session.Status == TrainingSessionStatus.Published,
                cancellationToken)
            .ConfigureAwait(false);
    }

    /// <inheritdoc />
    public async Task<TrainingSession?> GetEnrolledInAsync(
        TrainingSessionId id,
        CancellationToken cancellationToken = default)
    {
        return await schedulingDbContext.TrainingSessions
            .FirstOrDefaultAsync(session => session.Id == id, cancellationToken)
            .ConfigureAwait(false);
    }

    /// <summary>
    /// Finds every session of a training, whoever its trainer.
    /// </summary>
    public async Task<IReadOnlyList<TrainingSession>> GetByTrainingIdAsync(
        TrainingId trainingId,
        CancellationToken cancellationToken = default)
    {
        return await schedulingDbContext.TrainingSessions
            .Where(session => session.TrainingId == trainingId)
            .ToListAsync(cancellationToken)
            .ConfigureAwait(false);
    }

    /// <summary>
    /// Finds every session of a trainer, whatever its training.
    /// </summary>
    public async Task<IReadOnlyList<TrainingSession>> GetByTrainerIdAsync(
        TrainerId trainerId,
        CancellationToken cancellationToken = default)
    {
        return await schedulingDbContext.TrainingSessions
            .Where(session => session.TrainerId == trainerId)
            .ToListAsync(cancellationToken)
            .ConfigureAwait(false);
    }

    /// <inheritdoc />
    public async Task<PagedResult<TrainingSession>> GetPageByTrainingAndTrainerAsync(
        TrainingId trainingId,
        TrainerId trainerId,
        PageRequest paging,
        CancellationToken cancellationToken = default)
        => await schedulingDbContext.TrainingSessions
            .AsNoTracking()
            .Where(session => session.TrainingId == trainingId && session.TrainerId == trainerId)
            .NewestFirst<TrainingSession, TrainingSessionId>()
            .ToPagedResultAsync(paging, cancellationToken)
            .ConfigureAwait(false);

    /// <inheritdoc />
    public async Task<IReadOnlyList<TrainingSession>> GetForEnrollmentsAsync(
        IReadOnlyCollection<TrainingSessionId> ids,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(ids);

        return await schedulingDbContext.TrainingSessions
            .AsNoTracking()
            .Where(session => ids.Contains(session.Id))
            .ToListAsync(cancellationToken)
            .ConfigureAwait(false);
    }

    /// <inheritdoc />
    public async Task<PagedResult<TrainingSession>> GetOfferedPageByTrainingAsync(
        TrainingId trainingId,
        DateTimeOffset now,
        PageRequest paging,
        CancellationToken cancellationToken = default)
        => await schedulingDbContext.TrainingSessions
            .AsNoTracking()
            .OfferedFor(trainingId, now)
            .ToPagedResultAsync(paging, cancellationToken)
            .ConfigureAwait(false);

    /// <inheritdoc />
    public async Task<IReadOnlyList<TrainingSession>> GetDueForEnrollmentSettlementAsync(
        DateTimeOffset now,
        int count,
        CancellationToken cancellationToken = default)
    {
        // The status, the flag and the close are columns, so the due set is found by the database;
        // whether a session is below its minimum is left to the domain, which settles every session
        // it is handed either way, so none comes back.
        return await schedulingDbContext.TrainingSessions
            .Where(session => session.Status == TrainingSessionStatus.Published
                              && !session.EnrollmentSettled
                              && session.EnrollmentPeriod != null
                              && session.EnrollmentPeriod.ClosesAt <= now)
            .OrderBy(session => session.EnrollmentPeriod!.ClosesAt)
            .Take(count)
            .ToListAsync(cancellationToken)
            .ConfigureAwait(false);
    }

    /// <inheritdoc />
    public async Task<IReadOnlyList<TrainingSession>> GetWithOverdueOccurrencesWithoutSheetsAsync(
        DateTimeOffset endedBefore,
        int count,
        CancellationToken cancellationToken = default)
        => await schedulingDbContext.TrainingSessions
            .Where(session => session.Status == TrainingSessionStatus.Published
                              && session.Occurrences.Any(occurrence =>
                                  !occurrence.NeedsReplacement && occurrence.Schedule.EndsAt <= endedBefore
                                  && !schedulingDbContext.AttendanceSheets.Any(sheet => sheet.TrainingOccurrenceId == occurrence.Id)))
            .OrderBy(session => session.CreatedOn)
            .Take(count)
            .ToListAsync(cancellationToken)
            .ConfigureAwait(false);

    /// <inheritdoc />
    public async Task<IReadOnlyList<TrainingSession>> GetWithEveryOccurrenceSettledAsync(
        int count,
        CancellationToken cancellationToken = default)
        => await schedulingDbContext.TrainingSessions
            .Where(session => session.Status == TrainingSessionStatus.Published
                              && session.Occurrences.Any()
                              && session.Occurrences.All(occurrence =>
                                  schedulingDbContext.AttendanceSheets.Any(sheet =>
                                      sheet.TrainingOccurrenceId == occurrence.Id && sheet.Outcome != null)))
            .OrderBy(session => session.CreatedOn)
            .Take(count)
            .ToListAsync(cancellationToken)
            .ConfigureAwait(false);

    /// <summary>
    /// Registers a new session to be written when the unit of work commits.
    /// </summary>
    public void Add(TrainingSession trainingSession)
    {
        schedulingDbContext.TrainingSessions.Add(trainingSession);
    }

    /// <summary>
    /// Marks a session as changed.
    /// </summary>
    public void Update(TrainingSession trainingSession)
    {
        schedulingDbContext.MarkRootAsChanged(trainingSession);
    }

    /// <summary>
    /// Registers a session for removal, its occurrences with it.
    /// </summary>
    public void Delete(TrainingSession trainingSession)
    {
        schedulingDbContext.TrainingSessions.Remove(trainingSession);
    }

    /// <inheritdoc />
    public async Task<IReadOnlyList<TrainingSession>> GetWithExpiredOffersAsync(
        DateTimeOffset now, int count, CancellationToken cancellationToken = default)
    {
        // The months are taken from the instant, so the starts are compared as they are stored. A class planned on
        // 29 February is found up to a day late, and its requests give nothing meanwhile.
        var startOfAnEndedPriority = now.ToUniversalTime().AddMonths(-TrainingSession.PriorityMonths);

        return await schedulingDbContext.TrainingSessions
            .Where(session => session.EnrollmentPeriod != null &&
                (session.WaitingEntries.Any(entry => entry.ExpiresAt <= now
                    && entry.ExpiresAt != session.EnrollmentPeriod.ClosesAt)
                 || session.WaitingEntries.Any(entry => entry.ExpiresAt == null && entry.PriorityEndsAt <= now)
                 // Once a session began, only requests with a recorded end and nothing to answer for remain.
                 || (session.WaitingEntries.Any(entry => entry.PriorityEndsAt == null || entry.ExpiresAt != null)
                     && session.Occurrences.Any(day => !day.NeedsReplacement && day.Schedule.StartsAt <= now))
                 // While every class awaits a date the session never begins, and its first former slot counts.
                 // An invitation still open keeps its own deadline, so it would be found on every pass.
                 || (session.WaitingEntries.Any(entry => entry.PriorityEndsAt == null && (entry.ExpiresAt == null || entry.ExpiresAt <= now))
                     && session.Occurrences.All(day => day.PostponedAt != null)
                     && session.Occurrences.Any(day => day.Schedule.StartsAt <= startOfAnEndedPriority))))
            .OrderBy(session => session.WaitingEntries.Min(entry => entry.ExpiresAt))
            .Take(count)
            .ToListAsync(cancellationToken)
            .ConfigureAwait(false);
    }

    /// <inheritdoc />
    public async Task<IReadOnlyList<TrainingSession>> GetWaitingByMemberAsync(
        UserId member, CancellationToken cancellationToken = default)
        => await schedulingDbContext.TrainingSessions
            .Where(session => session.WaitingEntries.Any(entry => entry.Member == member))
            .ToListAsync(cancellationToken)
            .ConfigureAwait(false);

    /// <inheritdoc />
    public async Task<TrainingSession?> GetWaitedForAsync(
        TrainingSessionId id, UserId member, CancellationToken cancellationToken = default)
        => await schedulingDbContext.TrainingSessions
            .FirstOrDefaultAsync(
                session => session.Id == id && session.WaitingEntries.Any(entry => entry.Member == member),
                cancellationToken)
            .ConfigureAwait(false);

    /// <inheritdoc />
    public async Task<IReadOnlyList<TrainingSessionId>> GetOpeningToWaitingMembersAsync(
        DateTimeOffset now, CancellationToken cancellationToken = default)
    {
        // The window is a column and a constant, so the database finds it. Who is next is left to the domain.
        var from = now + TrainingSession.MinimumPriorityOfferDuration;
        var until = now + TrainingSession.PriorityLeadTime;
        return await schedulingDbContext.TrainingSessions
            .Where(session => session.Status == TrainingSessionStatus.Published && !session.KeptForItsParticipants
                              && session.EnrollmentPeriod != null
                              && session.EnrollmentPeriod.OpensAt >= from && session.EnrollmentPeriod.OpensAt <= until
                              && schedulingDbContext.TrainingSessions.Any(other =>
                                  other.TrainingId == session.TrainingId && other.Id != session.Id
                                  && other.WaitingEntries.Any(entry => entry.RequestedAt != null && !entry.PrioritySpent)))
            .OrderBy(session => session.EnrollmentPeriod!.OpensAt).ThenBy(session => session.Id)
            .Select(session => session.Id)
            .ToListAsync(cancellationToken)
            .ConfigureAwait(false);
    }

    /// <inheritdoc />
    public async Task<IReadOnlyList<TrainingSession>> GetOthersWaitedForAsync(
        TrainingSessionId id, UserId? member, CancellationToken cancellationToken = default)
    {
        var others = schedulingDbContext.TrainingSessions.Where(session => session.Id != id
            && schedulingDbContext.TrainingSessions.Any(same => same.Id == id && same.TrainingId == session.TrainingId));
        others = member is null
            ? others.Where(session => session.WaitingEntries.Any())
            : others.Where(session => session.WaitingEntries.Any(entry => entry.Member == member));

        return await others.ToListAsync(cancellationToken).ConfigureAwait(false);
    }
}
