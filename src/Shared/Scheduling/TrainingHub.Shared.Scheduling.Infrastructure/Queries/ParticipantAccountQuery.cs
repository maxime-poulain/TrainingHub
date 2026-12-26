using Microsoft.EntityFrameworkCore;
using TrainingHub.Shared.Application.Notifications;
using TrainingHub.Shared.Application.Queries;
using TrainingHub.Shared.Infrastructure.ThirdParty.Identity;
using TrainingHub.Shared.Scheduling.Application.Projections;
using TrainingHub.Shared.Scheduling.Application.Queries;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.EnrollmentAggregate;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.EnrollmentAggregate.ValueObjects;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.FeedbackAnswerAggregate.ValueObjects;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.RemovedAnswerAggregate;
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
    ITrainerAccountQuery trainers,
    TimeProvider timeProvider)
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
            .SelectMany(session => session.Occurrences, (session, day) => new { Day = day, session.Delivery })
            .Where(item => item.Day.PostponedAt == null)
            .ToListAsync(cancellationToken);
        var current = days.SingleOrDefault(item => item.Day.Id == movedDay
            && item.Day.Schedule.StartsAt == start && item.Day.Schedule.EndsAt == end);
        if (current is null)
        {
            return new OverlappingCommitmentsDto([], []);
        }

        var simultaneous = from session in published
                           where session.Id != movedSession
                           from day in session.Occurrences
                           where day.PostponedAt == null && day.Schedule.StartsAt < end && day.Schedule.EndsAt > start
                           select new { session.Id, DayId = day.Id, session.TrainerId, day.ReplacementTrainerId };
        var slots = await simultaneous.ToListAsync(cancellationToken);
        var sessions = slots.Select(slot => slot.Id).Distinct().ToList();
        var seats = Appointments.Confirmed(schedulingDbContext);
        var others = sessions.Count == 0 ? [] : await seats
            .Where(other => sessions.Contains(other.TrainingSessionId)
                && seats.Any(seat => seat.TrainingSessionId == movedSession && seat.Participant == other.Participant))
            .ToListAsync(cancellationToken);
        return new OverlappingCommitmentsDto(
            [.. others.Where(other => slots.Exists(slot => slot.Id == other.TrainingSessionId && !other.HasDeclined(slot.DayId)))
                .Select(other => other.Participant.Value).Distinct()],
            [.. slots.Select(slot => (slot.ReplacementTrainerId ?? slot.TrainerId).Value).Distinct()])
        {
            Travel = current.Delivery is { Location: not null } delivery
                ? await TravelWarningsAsync(movedSession, movedDay, delivery, [.. days.Select(item => item.Day)], cancellationToken)
                : []
        };
    }

    private async Task<Dictionary<Guid, string>> TravelWarningsAsync(
        TrainingSessionId sessionId, TrainingOccurrenceId dayId, DeliveryConfiguration delivery,
        TrainingOccurrence[] days, CancellationToken cancellationToken)
    {
        var schedule = days.Single(day => day.Id == dayId).Schedule;
        var warnings = new Dictionary<Guid, string>();
        var seats = Appointments.Confirmed(schedulingDbContext);
        var participants = await seats.Where(seat => seat.TrainingSessionId == sessionId).ToListAsync(cancellationToken);
        var onsite = participants.Where(seat => seat.SeatHeldOn(dayId) == DeliveryChoice.Onsite)
            .ToDictionary(seat => seat.Participant);
        if (onsite.Count == 0)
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
            seats.Where(seat => onsite.Keys.Contains(seat.Participant)), cancellationToken);
        attendance.AddRange(await Appointments.GuestAttendanceAsync(Appointments.Guests(schedulingDbContext)
            .Where(guest => onsite.Keys.Contains(guest.Enrollment.Participant)
                && guest.Day.Schedule.StartsAt < until && guest.Day.Schedule.EndsAt > from), cancellationToken));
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
        foreach (var (member, enrollment) in onsite)
        {
            var places = days.Where(day => !enrollment.HasDeclined(day.Id)).ToLookup(day => day.Id == dayId, day => (day.Schedule,
                enrollment.SeatHeldOn(day.Id) == DeliveryChoice.Onsite ? delivery.At(day.ReplacementVenue).Location : null));
            var result = MemberCommitments.CheckAttendance(places[true], [.. commitments[member]], otherDates: places[false]);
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
    public async Task<VenueChangeRecipientsDto?> GetForVenueChangeAsync(
        Guid trainingSessionId,
        Guid trainingOccurrenceId,
        DateTimeOffset changedAt,
        CancellationToken cancellationToken = default)
    {
        var sessionId = TrainingSessionId.Create(trainingSessionId);
        var occurrenceId = TrainingOccurrenceId.Create(trainingOccurrenceId);
        var read = await Appointments.Published(schedulingDbContext)
            .Where(session => session.Id == sessionId)
            .SelectMany(session => session.Occurrences, (session, day) => new { Day = day, session.Delivery, session.TrainerId })
            .SingleOrDefaultAsync(item => item.Day.Id == occurrenceId, cancellationToken)
            .ConfigureAwait(false);

        // A later change has its own notice, and a class that awaits a date or has started has no
        // journey left to plan.
        if (read is not { Day: { AwaitsNewDate: false } day, Delivery: { } delivery }
            || day.VenueChanges.LastOrDefault() is not { } change || change.ChangedAt != changedAt
            || day.FirstStart <= timeProvider.GetUtcNow())
        {
            return null;
        }

        var enrollments = await Appointments.Confirmed(schedulingDbContext)
            .Where(enrollment => enrollment.TrainingSessionId == sessionId)
            .ToListAsync(cancellationToken)
            .ConfigureAwait(false);
        var guests = await GuestsOf(occurrenceId).Where(guest => guest.Seat == DeliveryChoice.Onsite)
            .Select(guest => guest.Enrollment.Participant).ToListAsync(cancellationToken).ConfigureAwait(false);
        List<Guid> onsite = [.. enrollments.Where(enrollment => enrollment.SeatExpectedOn(occurrenceId) == DeliveryChoice.Onsite)
            .Select(enrollment => enrollment.Participant).Concat(guests).Select(participant => participant.Value)];

        return new VenueChangeRecipientsDto(
            new MovedClassNotice(new NoticeSchedule(day.Schedule.StartsAt, day.Schedule.EndsAt),
                SessionAccess.OnsiteAt(change.NewVenue.Location).ToNotice()),
            delivery.RemoteAccess is not null,
            onsite.Count == 0 ? [] : await AccountsOfAsync(onsite, cancellationToken).ConfigureAwait(false))
        {
            // Whoever may read the requests now, which an earlier assignment no longer allows.
            TrainersWithRequestsToCheck =
                AccommodationProjections.CountFor(day, enrollments, timeProvider.GetUtcNow()).ToCheckAgain > 0
                    ? [.. new[] { read.TrainerId, day.ReplacementTrainerId ?? read.TrainerId }.Distinct().Select(id => id.Value)]
                    : []
        };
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

        var enrolled = await schedulingDbContext.Enrollments
            .AsNoTracking()
            .Where(enrollment => enrollment.TrainingSessionId == sessionId
                                 && enrollment.Status == EnrollmentStatus.Confirmed
                                 && schedulingDbContext.TrainingSessions.Any(session =>
                                     session.Id == sessionId && session.Status == TrainingSessionStatus.Published
                                     && session.Occurrences.Any(occurrence =>
                                         occurrence.Id == occurrenceId && occurrence.PostponedAt != null
                                         && occurrence.Schedule.StartsAt == startsAt)))
            .ToListAsync(cancellationToken)
            .ConfigureAwait(false);
        var guests = await GuestsOf(occurrenceId).Where(guest => guest.Day.PostponedAt != null && guest.Day.Schedule.StartsAt == startsAt)
            .Select(guest => guest.Enrollment.Participant).ToListAsync(cancellationToken).ConfigureAwait(false);
        List<Guid> expected = [.. enrolled.Where(enrollment => !enrollment.HasDeclined(occurrenceId))
            .Select(enrollment => enrollment.Participant).Concat(guests).Select(participant => participant.Value)];

        return expected.Count == 0 ? [] : await AccountsOfAsync(expected, cancellationToken).ConfigureAwait(false);
    }

    /// <inheritdoc />
    public async Task<IReadOnlyList<ParticipantAccountDto>> GetForRescheduleAsync(
        Guid trainingSessionId,
        Guid trainingOccurrenceId,
        CancellationToken cancellationToken = default)
    {
        var sessionId = TrainingSessionId.Create(trainingSessionId);
        var occurrenceId = TrainingOccurrenceId.Create(trainingOccurrenceId);
        var enrolled = (await Appointments.Confirmed(schedulingDbContext)
                .Where(enrollment => enrollment.TrainingSessionId == sessionId)
                .ToListAsync(cancellationToken)
                .ConfigureAwait(false))
            .FindAll(enrollment => !enrollment.HasDeclined(occurrenceId));
        if (enrolled.Count == 0)
        {
            return [];
        }

        var day = await Appointments.Published(schedulingDbContext)
            .Where(session => session.Id == sessionId)
            .SelectMany(session => session.Occurrences)
            .SingleOrDefaultAsync(occurrence => occurrence.Id == occurrenceId, cancellationToken)
            .ConfigureAwait(false);

        // Offered as the move stands when the notice leaves: a class moved again, begun or back at
        // the hour its participant agreed to asks for no answer (ADR 0196).
        var answerable = day is { AwaitsNewDate: false, InterruptedStart: null } && day.Schedule.StartsAt > timeProvider.GetUtcNow()
            ? enrolled.Where(enrollment => OccurrenceReschedule.SlotLeftSince(enrollment.EnrolledAt, day.Reschedules, day.Schedule) is not null)
                .Select(enrollment => enrollment.Participant.Value).ToHashSet()
            : [];
        var accounts = await AccountsOfAsync(enrolled.ConvertAll(enrollment => enrollment.Participant.Value), cancellationToken)
            .ConfigureAwait(false);

        var priced = HoldersOfAPricedSeat(enrolled);

        return
        [
            .. accounts.Select(account => account with
            {
                MayDecline = answerable.Contains(account.AccountId),
                SeatHasAPrice = priced.Contains(account.AccountId)
            })
        ];
    }

    /// <inheritdoc />
    public async Task<IReadOnlyList<ParticipantAccountDto>> GetForOccurrenceCancellationAsync(
        Guid trainingSessionId,
        Guid trainingOccurrenceId,
        CancellationToken cancellationToken = default)
    {
        var sessionId = TrainingSessionId.Create(trainingSessionId);
        var occurrenceId = TrainingOccurrenceId.Create(trainingOccurrenceId);
        var canceled = await schedulingDbContext.TrainingSessions
            .AsNoTracking()
            .Where(session => session.Id == sessionId && session.Status == TrainingSessionStatus.Published)
            .Select(session => session.CanceledOccurrences)
            .SingleOrDefaultAsync(cancellationToken)
            .ConfigureAwait(false);
        if (canceled?.FirstOrDefault(occurrence => occurrence.TrainingOccurrenceId == occurrenceId) is not { } occurrence)
        {
            return [];
        }

        var enrolled = await schedulingDbContext.Enrollments
            .AsNoTracking()
            .Where(enrollment => enrollment.TrainingSessionId == sessionId && enrollment.Status == EnrollmentStatus.Confirmed)
            .ToListAsync(cancellationToken)
            .ConfigureAwait(false);

        var accounts = await AccountsOfAsync(
                [.. enrolled.Where(item => occurrence.WasPromisedTo(item.EnrolledAt) && !item.HasDeclined(occurrenceId)).Select(item => item.Participant.Value)],
                cancellationToken)
            .ConfigureAwait(false);
        var priced = HoldersOfAPricedSeat(enrolled);

        return [.. accounts.Select(account => account with { SeatHasAPrice = priced.Contains(account.AccountId) })];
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
        // stored document, so the session's enrollments are read whole and judged here. Whoever is on break for
        // every one of them reads the new room when they return (ADR 0199).
        var enrollments = await schedulingDbContext.Enrollments
            .AsNoTracking()
            .Where(enrollment => enrollment.TrainingSessionId == sessionId
                                 && enrollment.Status == EnrollmentStatus.Confirmed)
            .ToListAsync(cancellationToken)
            .ConfigureAwait(false);

        var participants = enrollments
            .Where(enrollment => occurrences.Exists(occurrence => enrollment.SeatExpectedOn(occurrence) == DeliveryChoice.Remote))
            .Select(enrollment => enrollment.Participant)
            .ToList();

        // Whoever makes up one of its classes remotely opens the same room, until that class ends (ADR 0200).
        var now = timeProvider.GetUtcNow();
        participants.AddRange(await Appointments.Guests(schedulingDbContext)
            .Where(guest => guest.Session.Id == sessionId && guest.Seat == DeliveryChoice.Remote
                && (guest.Day.PostponedAt != null || guest.Day.Schedule.EndsAt > now))
            .Select(guest => guest.Enrollment.Participant)
            .ToListAsync(cancellationToken)
            .ConfigureAwait(false));

        return participants.Count == 0
            ? []
            : await AccountsOfAsync(participants.ConvertAll(participant => participant.Value), cancellationToken)
                .ConfigureAwait(false);
    }

    private IQueryable<BookedGuest> GuestsOf(TrainingOccurrenceId occurrenceId)
        => Appointments.Guests(schedulingDbContext).Where(guest => guest.Day.Id == occurrenceId);

    /// <inheritdoc />
    public async Task<ParticipantAccountDto?> GetByParticipantIdAsync(
        Guid participantId,
        CancellationToken cancellationToken = default)
        => (await AccountsOfAsync([participantId], cancellationToken).ConfigureAwait(false)).SingleOrDefault();

    /// <inheritdoc />
    public async Task<ParticipantAccountDto?> GetByEnrollmentIdAsync(
        Guid enrollmentId,
        Guid participantId,
        CancellationToken cancellationToken = default)
    {
        if (await GetByParticipantIdAsync(participantId, cancellationToken).ConfigureAwait(false) is not { } account)
        {
            return null;
        }

        var id = EnrollmentId.Create(enrollmentId);
        var participant = UserId.Create(participantId);
        var agreedPrice = await schedulingDbContext.Enrollments
            .AsNoTracking()
            .Where(enrollment => enrollment.Id == id && enrollment.Participant == participant)
            .Select(enrollment => enrollment.AgreedPrice)
            .SingleOrDefaultAsync(cancellationToken)
            .ConfigureAwait(false);

        return account with { SeatHasAPrice = agreedPrice is { IsFree: false } };
    }

    /// <inheritdoc />
    public async Task<WarnedAuthorDto?> GetByRemovedAnswerIdAsync(
        Guid removedAnswerId, CancellationToken cancellationToken = default)
    {
        var id = RemovedAnswerId.Create(removedAnswerId);
        var removed = await schedulingDbContext.RemovedAnswers.AsNoTracking()
            .FirstOrDefaultAsync(answer => answer.Id == id, cancellationToken)
            .ConfigureAwait(false);
        if (removed is not { Author: { } author }
            || await GetByParticipantIdAsync(author.Value, cancellationToken).ConfigureAwait(false) is not { } account)
        {
            return null;
        }

        var training = await schedulingDbContext.TrainingSessions.AsNoTracking()
            .Where(session => session.Id == removed.TrainingSessionId)
            .Select(session => session.TrainingId)
            .FirstOrDefaultAsync(cancellationToken)
            .ConfigureAwait(false);

        var right = await schedulingDbContext.FeedbackRights.AsNoTracking()
            .FirstOrDefaultAsync(stored => stored.Id == author, cancellationToken)
            .ConfigureAwait(false);

        return new WarnedAuthorDto(account, training?.Value, removed.Subject == ReviewSubject.Trainer,
            FeedbackProjections.ToRemovalCostDto(right, removed.RemovedAt));
    }

    // Each seat keeps the price agreed to when it was taken, which may not be its neighbor's.
    private static HashSet<Guid> HoldersOfAPricedSeat(List<Enrollment> enrollments)
        => [.. enrollments.Where(enrollment => !enrollment.AgreedPrice.IsFree).Select(enrollment => enrollment.Participant.Value)];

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
