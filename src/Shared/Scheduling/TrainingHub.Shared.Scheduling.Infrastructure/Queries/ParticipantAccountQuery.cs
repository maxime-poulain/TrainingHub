using Microsoft.EntityFrameworkCore;
using TrainingHub.Shared.Application.Queries;
using TrainingHub.Shared.Infrastructure.ThirdParty.Identity;
using TrainingHub.Shared.Scheduling.Application.Projections;
using TrainingHub.Shared.Scheduling.Application.Queries;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.EnrollmentAggregate.ValueObjects;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.TrainingSessionAggregate;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.TrainingSessionAggregate.ValueObjects;
using TrainingHub.Shared.Scheduling.Infrastructure.ThirdParty.EfCore;

namespace TrainingHub.Shared.Scheduling.Infrastructure.Queries;

/// <inheritdoc />
/// <remarks>
/// Two stores, and two contexts for it, as the trainer's account query in the Catalog takes: who
/// holds a seat is a row of <see cref="SchedulingDbContext"/>, and the address, the name and the
/// language are columns of <see cref="TrainingIdentityDbContext"/>, which no context owns. Neither
/// has been taught about the other. The reschedule check resolves neighboring teaching assignments
/// through the Catalog's account query in one batch.
/// <para>
/// Nothing is tracked: this runs in the scope the delivery worker opened, and that change tracker
/// has no business holding an enrollment nobody is going to change.
/// </para>
/// </remarks>
public sealed class ParticipantAccountQuery(
    SchedulingDbContext schedulingDbContext,
    TrainingIdentityDbContext identityContext,
    ITrainerAccountQuery trainers)
    : IParticipantAccountQuery
{
    /// <inheritdoc />
    public async Task<OverlappingCommitmentsDto> GetOverlappingCommitmentsAsync(
        Guid sessionId, Guid occurrenceId, DateTimeOffset start, DateTimeOffset end,
        CancellationToken cancellationToken)
    {
        var movedSession = TrainingSessionId.Create(sessionId);
        var movedDay = TrainingOccurrenceId.Create(occurrenceId);
        var published = Appointments.Published(schedulingDbContext);
        var days = await published.Where(session => session.Id == movedSession)
            .SelectMany(session => session.Occurrences, (session, day) => new { day.Id, day.Schedule, day.PostponedAt, session.Delivery })
            .Where(day => day.PostponedAt == null)
            .ToListAsync(cancellationToken);
        var current = days.SingleOrDefault(day => day.Id == movedDay
            && day.Schedule.StartsAt == start && day.Schedule.EndsAt == end);
        if (current is null)
        {
            return new OverlappingCommitmentsDto([], []);
        }

        var simultaneous = from session in published
                           where session.Id != movedSession
                           from day in session.Occurrences
                           where day.PostponedAt == null && day.Schedule.StartsAt < end && day.Schedule.EndsAt > start
                           select new { session.Id, session.TrainerId, day.ReplacementTrainerId };
        var seats = Appointments.Confirmed(schedulingDbContext);
        var participants = await seats
            .Where(seat => seat.TrainingSessionId == movedSession
                && seats.Any(other => other.Participant == seat.Participant
                    && simultaneous.Any(slot => slot.Id == other.TrainingSessionId)))
            .Select(seat => seat.Participant)
            .ToListAsync(cancellationToken);
        var assignments = await simultaneous.Select(slot => new { slot.TrainerId, slot.ReplacementTrainerId })
            .Distinct().ToListAsync(cancellationToken);
        return new OverlappingCommitmentsDto(participants.ConvertAll(member => member.Value),
            [.. assignments.Select(slot => (slot.ReplacementTrainerId ?? slot.TrainerId).Value).Distinct()])
        {
            Travel = current.Delivery?.Location is { } location
                ? await TravelWarningsAsync(movedSession, movedDay, current.Schedule, location,
                    [.. days.Where(day => day.Id != movedDay).Select(day => day.Schedule)], cancellationToken)
                : []
        };
    }

    private async Task<Dictionary<Guid, string>> TravelWarningsAsync(
        TrainingSessionId sessionId, TrainingOccurrenceId dayId, OccurrenceSchedule schedule,
        TrainingLocation location, OccurrenceSchedule[] otherDates, CancellationToken cancellationToken)
    {
        var warnings = new Dictionary<Guid, string>();
        var seats = Appointments.Confirmed(schedulingDbContext);
        var participants = await seats.Where(seat => seat.TrainingSessionId == sessionId).ToListAsync(cancellationToken);
        var onsite = participants.Where(seat => seat.SeatHeldOn(dayId) == DeliveryChoice.Onsite)
            .Select(seat => seat.Participant).ToArray();
        if (onsite.Length == 0)
        {
            return warnings;
        }

        // Bound both queries to nearby sessions and resolve trainer accounts in one batch.
        var from = schedule.StartsAt.AddMinutes(-MemberCommitments.TravelMinutes);
        var until = schedule.EndsAt.AddMinutes(MemberCommitments.TravelMinutes);
        var nearby = Appointments.Published(schedulingDbContext)
            .Where(session => session.Id != sessionId && session.Occurrences.Any(day =>
                day.PostponedAt == null && day.Schedule.StartsAt < until && day.Schedule.EndsAt > from));
        var attendance = await Appointments.AttendanceAsync(nearby,
            seats.Where(seat => onsite.Contains(seat.Participant)), cancellationToken);
        var teaching = await Appointments.TeachingAsync(nearby, null, cancellationToken);
        if (teaching.Count != 0)
        {
            var accounts = await trainers.FindAccountIdsAsync(
                [.. teaching.Select(row => row.Trainer.Value).Distinct()], cancellationToken);
            foreach (var (trainer, appointment) in teaching)
            {
                if (accounts.TryGetValue(trainer.Value, out var account))
                {
                    attendance.Add((UserId.Create(account), appointment));
                }
            }
        }

        var commitments = attendance.ToLookup(row => row.Member, row => row.Appointment);
        foreach (var member in onsite)
        {
            var result = MemberCommitments.CheckAttendance([schedule], location, [.. commitments[member]], otherDates: otherDates);
            result.Switch(() => { }, errors =>
            {
                if (errors[0].ErrorCode == TrainingSessionErrorCodes.TravelWarning)
                {
                    warnings.Add(member.Value, errors[0].ErrorMessage);
                }
            });
        }

        return warnings;
    }

    /// <inheritdoc />
    public async Task<MaintainedSessionDto?> GetMaintainedSessionAsync(
        Guid trainingSessionId,
        DateTimeOffset now,
        CancellationToken cancellationToken = default)
    {
        var id = TrainingSessionId.Create(trainingSessionId);
        var days = await schedulingDbContext.TrainingSessions
            .AsNoTracking()
            .Where(session => session.Id == id && session.Status == TrainingSessionStatus.Published && session.KeptForItsParticipants)
            .SelectMany(session => session.Occurrences, (session, day) =>
                new { session.TrainingId, day.Schedule.StartsAt, day.Schedule.EndsAt, day.PostponedAt })
            .ToListAsync(cancellationToken)
            .ConfigureAwait(false);

        if (days.All(day => day.EndsAt <= now) || days.Any(day => day.PostponedAt.HasValue))
        {
            return null;
        }

        var accounts = await GetByTrainingSessionIdAsync(trainingSessionId, cancellationToken).ConfigureAwait(false);
        var confirmed = accounts.Where(account => account.CanceledEnrollmentId is null).ToList();
        return confirmed.Count == 0
            ? null
            : new MaintainedSessionDto(days[0].TrainingId.Value, days.Min(day => day.StartsAt), confirmed);
    }

    /// <inheritdoc />
    public async Task<IReadOnlyList<ParticipantAccountDto>> GetForPostponementAsync(
        Guid trainingSessionId,
        Guid trainingOccurrenceId,
        DateTimeOffset startsAt,
        CancellationToken cancellationToken = default)
    {
        var sessionId = TrainingSessionId.Create(trainingSessionId);
        var occurrenceId = TrainingOccurrenceId.Create(trainingOccurrenceId);

        var confirmed = await schedulingDbContext.Enrollments
            .AsNoTracking()
            .Where(enrollment => enrollment.TrainingSessionId == sessionId
                                 && enrollment.Status == EnrollmentStatus.Confirmed
                                 && schedulingDbContext.TrainingSessions.Any(session =>
                                     session.Id == sessionId && session.Status == TrainingSessionStatus.Published
                                     && session.Occurrences.Any(occurrence =>
                                         occurrence.Id == occurrenceId && occurrence.PostponedAt != null
                                         && occurrence.Schedule.StartsAt == startsAt)))
            .Select(enrollment => enrollment.Participant)
            .ToListAsync(cancellationToken)
            .ConfigureAwait(false);

        return confirmed.Count == 0
            ? []
            : await AccountsOfAsync(confirmed.ConvertAll(member => member.Value), cancellationToken)
                .ConfigureAwait(false);
    }

    /// <inheritdoc />
    public async Task<IReadOnlyList<ParticipantAccountDto>> GetByTrainingSessionIdAsync(
        Guid trainingSessionId,
        CancellationToken cancellationToken = default)
    {
        var sessionId = TrainingSessionId.Create(trainingSessionId);

        var participants = await schedulingDbContext.Enrollments
            .AsNoTracking()
            .Where(enrollment => enrollment.TrainingSessionId == sessionId
                                 && (enrollment.Status == EnrollmentStatus.Confirmed
                                     || enrollment.Status == EnrollmentStatus.Canceled))
            .Select(enrollment => new { enrollment.Participant, enrollment.Id, enrollment.CanceledAt })
            .ToListAsync(cancellationToken)
            .ConfigureAwait(false);

        if (participants.Count == 0)
        {
            return [];
        }

        var canceled = participants
            .Where(item => item.CanceledAt.HasValue)
            .ToDictionary(item => item.Participant.Value, item => item.Id.Value);
        return await AccountsOfAsync(participants.ConvertAll(item => item.Participant.Value), cancellationToken, canceled)
            .ConfigureAwait(false);
    }

    /// <inheritdoc />
    public async Task<IReadOnlyList<ParticipantAccountDto>> GetRemoteByTrainingSessionIdAsync(
        Guid trainingSessionId,
        CancellationToken cancellationToken = default)
    {
        var sessionId = TrainingSessionId.Create(trainingSessionId);

        var occurrences = await schedulingDbContext.TrainingSessions
            .AsNoTracking()
            .Where(session => session.Id == sessionId)
            .SelectMany(session => session.Occurrences.Select(occurrence => occurrence.Id))
            .ToListAsync(cancellationToken)
            .ConfigureAwait(false);

        // Whoever follows at least one occurrence remotely opens the remote room, whichever seat they
        // enrolled in (ADR 0142). The seat held for an occurrence is read from the enrollment's changes, one
        // stored document, so the session's enrollments are read whole and judged here.
        var enrollments = await schedulingDbContext.Enrollments
            .AsNoTracking()
            .Where(enrollment => enrollment.TrainingSessionId == sessionId
                                 && enrollment.Status == EnrollmentStatus.Confirmed)
            .ToListAsync(cancellationToken)
            .ConfigureAwait(false);

        var participants = enrollments
            .Where(enrollment => enrollment.SeatsHeldOver(occurrences).Contains(DeliveryChoice.Remote.Name))
            .Select(enrollment => enrollment.Participant)
            .ToList();

        return participants.Count == 0
            ? []
            : await AccountsOfAsync(participants.ConvertAll(participant => participant.Value), cancellationToken)
                .ConfigureAwait(false);
    }

    /// <inheritdoc />
    public async Task<ParticipantAccountDto?> GetByParticipantIdAsync(
        Guid participantId,
        CancellationToken cancellationToken = default)
        => (await AccountsOfAsync([participantId], cancellationToken).ConfigureAwait(false)).SingleOrDefault();

    private async Task<IReadOnlyList<ParticipantAccountDto>> AccountsOfAsync(
        List<Guid> userIds,
        CancellationToken cancellationToken,
        IReadOnlyDictionary<Guid, Guid>? canceled = null)
    {
        // The address, the name and the language in one projection: a notice needs all three, and
        // they are columns of the same store (ADR 0091). The name and the preference are outer
        // joins, because an account that never stated either still has to be written to.
        var accounts = await identityContext.Users
            .AsNoTracking()
            .Where(user => userIds.Contains(user.Id) && user.Email != null && user.Email != "")
            .Select(user => new
            {
                user.Id,
                Email = user.Email!,
                Firstname = identityContext.Set<AccountName>()
                    .Where(name => name.UserId == user.Id)
                    .Select(name => name.Firstname)
                    .FirstOrDefault(),
                Lastname = identityContext.Set<AccountName>()
                    .Where(name => name.UserId == user.Id)
                    .Select(name => name.Lastname)
                    .FirstOrDefault(),
                Language = identityContext.Set<AccountLanguage>()
                    .Where(preference => preference.UserId == user.Id)
                    .Select(preference => preference.Language)
                    .FirstOrDefault()
            })
            .ToListAsync(cancellationToken)
            .ConfigureAwait(false);

        return accounts.ConvertAll(account => new ParticipantAccountDto(
            account.Email, account.Firstname, account.Lastname, account.Language)
        {
            AccountId = account.Id,
            CanceledEnrollmentId = canceled is not null && canceled.TryGetValue(account.Id, out var id) ? id : null
        });
    }
}
