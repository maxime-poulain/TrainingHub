using System.Linq.Expressions;
using Microsoft.EntityFrameworkCore;
using TrainingHub.Shared.Application.Queries;
using TrainingHub.Shared.Common.Pagination;
using TrainingHub.Shared.Scheduling.Application.Dtos.PersonalCalendars;
using TrainingHub.Shared.Scheduling.Application.Projections;
using TrainingHub.Shared.Scheduling.Application.Queries;
using TrainingHub.Shared.Scheduling.Domain;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.EnrollmentAggregate;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.EnrollmentAggregate.ValueObjects;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.MakeUpAggregate.ValueObjects;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.TrainingSessionAggregate;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.TrainingSessionAggregate.ValueObjects;
using TrainingHub.Shared.Scheduling.Infrastructure.ThirdParty.EfCore;

namespace TrainingHub.Shared.Scheduling.Infrastructure.Queries;

/// <summary>Merge attendance and teaching before paging so overlaps and short trips survive page boundaries.</summary>
public sealed class PersonalCalendarQuery(
    SchedulingDbContext context, ITrainingTitleQuery titles, TimeProvider clock)
    : IPersonalCalendarQuery
{
    private const string Participant = "Participant";
    private const string Trainer = "Trainer";

    // At most one such enrollment exists per member and session. Withdrawn and refused ones hold nothing.
    private static readonly Expression<Func<Enrollment, bool>> HoldsASeat = item =>
        item.Status == EnrollmentStatus.Confirmed || item.Status == EnrollmentStatus.Canceled
        || item.Status == EnrollmentStatus.Excluded || item.Status == EnrollmentStatus.Left;

    private static readonly Func<Enrollment, bool> HeldASeat = HoldsASeat.Compile();

    /// <inheritdoc />
    public async Task<PagedResult<PersonalCalendarEntryDto>> GetAsync(ICurrentUserService caller, PageRequest paging, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(caller);
        ArgumentNullException.ThrowIfNull(paging);

        var participant = UserId.Create(caller.UserId);
        var trainer = caller.IsTrainer ? TrainerId.Create(caller.TrainerId) : null;
        var enrollments = await context.VisibleEnrollments(clock.GetUtcNow()).AsNoTracking()
            .Where(item => item.Participant == participant).Where(HoldsASeat)
            .ToDictionaryAsync(item => item.TrainingSessionId, cancellationToken);

        var sessions = enrollments.Keys.ToList();
        if (sessions.Count == 0 && trainer is null)
        {
            return new([], paging.Page, paging.PageSize, 0);
        }

        var guests = await GuestPlacesAsync(enrollments.Values, cancellationToken);
        var hosts = guests.Keys.ToList();
        var slots = await (from session in context.TrainingSessions.AsNoTracking()
                           where session.Status == TrainingSessionStatus.Published
                               || session.Status == TrainingSessionStatus.Completed
                               || session.Status == TrainingSessionStatus.Canceled
                           from slot in session.Occurrences
                           where sessions.Contains(session.Id) || hosts.Contains(slot.Id)
                               || (trainer != null && (slot.ReplacementTrainerId == trainer
                                   || (slot.ReplacementTrainerId == null && session.TrainerId == trainer)))
                           select new Slot(session.Id, session.TrainingId, session.TrainerId, session.Delivery,
                               session.Cancellation, slot,
                               slot.PostponedAt != null, slot.Schedule.StartsAt, slot.Schedule.EndsAt))
            .ToListAsync(cancellationToken);

        var entries = slots.SelectMany(slot => slot.For(enrollments.GetValueOrDefault(slot.Session), trainer, guests.GetValueOrDefault(slot.Occurrence.Id)))
            .OrderBy(item => item.StartsAt ?? DateTimeOffset.MaxValue)
            .ThenBy(item => item.EndsAt)
            .ThenBy(item => item.TrainingOccurrenceId)
            .ThenBy(item => item.EnrollmentId)
            .ToList();

        var offset = paging.Offset;
        if (offset >= entries.Count)
        {
            return new([], paging.Page, paging.PageSize, entries.Count);
        }

        MarkOverlaps(entries);
        MarkShortTrips(entries, slots.ToDictionary(slot => slot.Occurrence.Id.Value));
        var page = entries.Skip(offset).Take(paging.PageSize).ToList();
        var trainings = slots.DistinctBy(slot => slot.Session).ToDictionary(slot => slot.Session.Value, slot => slot.Training.Value);
        var names = await titles.FindTitlesAsync([.. page.Select(item => trainings[item.TrainingSessionId]).Distinct()], cancellationToken);
        return new(page.ConvertAll(item => item with
        {
            TrainingTitle = names.GetValueOrDefault(trainings[item.TrainingSessionId]) ?? item.TrainingTitle
        }), paging.Page, paging.PageSize, entries.Count);
    }

    /// <inheritdoc />
    public async Task<PersonalCalendarExportDto> GetExportAsync(ICurrentUserService caller, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(caller);

        var now = clock.GetUtcNow();
        var participant = UserId.Create(caller.UserId);
        var trainer = caller.IsTrainer ? TrainerId.Create(caller.TrainerId) : null;
        var enrollments = (await context.VisibleEnrollments(now).AsNoTracking()
                .Where(item => item.Participant == participant)
                .ToListAsync(cancellationToken))
            .ToLookup(item => item.TrainingSessionId);

        // The make-up classes booked, missed ones included, and those booked once and lost since.
        var guests = await GuestPlacesAsync(enrollments.SelectMany(group => group).Where(HeldASeat), cancellationToken);
        var mine = enrollments.SelectMany(group => group).Select(item => item.Id).ToList();
        var lost = (await context.MakeUps.AsNoTracking()
                .Where(item => mine.Contains(item.EnrollmentId)
                    && item.Status != MakeUpStatus.Booked && item.Status != MakeUpStatus.Missed
                    && (item.BookedAt != null || item.PlaceLostAt != null))
                .ToListAsync(cancellationToken))
            .ConvertAll(item => item.Host!);

        var welcomed = new MakeUpPlaces(guests, [.. lost.Select(host => host.TrainingOccurrenceId)]);
        var hosts = guests.Values.Select(guest => guest.Session).Concat(lost.Select(host => host.TrainingSessionId)).ToList();
        var enrolled = enrollments.Select(group => group.Key).ToList();
        if (enrolled.Count == 0 && trainer is null)
        {
            return new(now, []);
        }

        // Whole sessions rather than slots: a canceled occurrence and an accepted invitation live in the
        // session's documents, and both can leave an event behind in a file imported earlier.
        var sessions = await context.TrainingSessions.AsNoTracking().AsSplitQuery()
            .Where(session => session.Status == TrainingSessionStatus.Published
                || session.Status == TrainingSessionStatus.Completed
                || session.Status == TrainingSessionStatus.Canceled)
            .Where(session => enrolled.Contains(session.Id) || hosts.Contains(session.Id)
                || (trainer != null && (session.TrainerId == trainer
                    || session.Occurrences.Any(slot => slot.ReplacementTrainerId == trainer)
                    || session.Replacements.Any(invitation => invitation.CandidateId == trainer
                        && invitation.Outcome == TrainerReplacement.Accepted))))
            .ToListAsync(cancellationToken);

        var names = await titles.FindTitlesAsync([.. sessions.Select(session => session.TrainingId.Value).Distinct()], cancellationToken);
        var commitments = sessions
            .SelectMany(session =>
            {
                var own = enrollments[session.Id].OrderByDescending(item => item.EnrolledAt).ToList();
                var title = names.GetValueOrDefault(session.TrainingId.Value) ?? own.FirstOrDefault()?.AgreedTitle?.Value
                    ?? guests.Values.FirstOrDefault(guest => guest.Session == session.Id)?.Enrollment.AgreedTitle?.Value;
                return Exported(session, own, trainer, welcomed).Select(item => item with { TrainingTitle = title });
            })
            .OrderBy(item => item.StartsAt)
            .ThenBy(item => item.TrainingOccurrenceId)
            .ThenBy(item => item.Role, StringComparer.Ordinal)
            .ToList();
        return new(now, commitments);
    }

    // One class of another session, booked to make up a missed one (ADR 0200). A booking outlives the session that
    // gave the class, so the slot alone decides whether it still shows, and it expires with its enrollment. One found
    // missed was given all the same, so it stays in the history (ENR-106).
    // A class is held once at most: a second booking would overlap the first, and a class that began welcomes no guest.
    private async Task<Dictionary<TrainingOccurrenceId, GuestPlace>> GuestPlacesAsync(
        IEnumerable<Enrollment> enrollments, CancellationToken cancellationToken)
    {
        var held = enrollments.ToDictionary(item => item.Id);
        var ids = held.Keys.ToList();
        var places = await context.MakeUps.AsNoTracking()
            .Where(item => ids.Contains(item.EnrollmentId)
                && (item.Status == MakeUpStatus.Booked || item.Status == MakeUpStatus.Missed))
            .ToListAsync(cancellationToken);
        return places.ToDictionary(item => item.Host!.TrainingOccurrenceId,
            item => new GuestPlace(held[item.EnrollmentId], item.Host!.TrainingSessionId, item.Seat!));
    }

    // One entry per occurrence and role. What is held comes from the page's own definition, and the rest
    // is what the member once held here: an event of an earlier file nothing else would correct.
    private static IEnumerable<ExportedCommitmentDto> Exported(
        TrainingSession session, List<Enrollment> own, TrainerId? trainer, MakeUpPlaces makeUps)
    {
        var enrollment = own.Find(item => HeldASeat(item));
        return session.Occurrences.SelectMany(occurrence => OfOccurrence(session, occurrence, enrollment,
                own.Count > 0 || makeUps.WasTheirs(occurrence.Id), trainer, makeUps.Held.GetValueOrDefault(occurrence.Id)))
            .Concat(session.CanceledOccurrences.SelectMany(canceled => OfCanceledOccurrence(session, canceled,
                makeUps.Lost.Contains(canceled.TrainingOccurrenceId) || own.Exists(item => canceled.WasPromisedTo(item.EnrolledAt)), trainer)));
    }

    private static IEnumerable<ExportedCommitmentDto> OfOccurrence(
        TrainingSession session, TrainingOccurrence occurrence, Enrollment? enrollment, bool wasTheirs, TrainerId? trainer, GuestPlace? guest)
    {
        var slot = new Slot(session.Id, session.TrainingId, session.TrainerId, session.Delivery, session.Cancellation,
            occurrence, occurrence.AwaitsNewDate, occurrence.Schedule.StartsAt, occurrence.Schedule.EndsAt);
        var held = slot.For(enrollment, trainer, guest).ToList();
        foreach (var entry in held)
        {
            yield return new ExportedCommitmentDto(entry.TrainingOccurrenceId, entry.TrainingTitle, entry.Role,
                Standing(slot, entry), entry.Seat, entry.Mode, entry.City, entry.IsReplacement, slot.Start, slot.End);
        }

        var lost = slot.IsCalledOff ? ExportedCommitmentDto.Canceled : ExportedCommitmentDto.GivenUp;
        if (wasTheirs && !held.Exists(entry => entry.Role == Participant))
        {
            yield return Former(occurrence.Id, occurrence.Schedule, Participant, lost);
        }

        if (WasToTeach(session, occurrence.Id, trainer) && !held.Exists(entry => entry.Role == Trainer))
        {
            yield return Former(occurrence.Id, occurrence.Schedule, Trainer, lost);
        }
    }

    private static IEnumerable<ExportedCommitmentDto> OfCanceledOccurrence(
        TrainingSession session, CanceledOccurrence canceled, bool wasTheirs, TrainerId? trainer)
    {
        if (wasTheirs)
        {
            yield return Former(canceled.TrainingOccurrenceId, canceled.Schedule, Participant, ExportedCommitmentDto.Canceled);
        }

        if (WasToTeach(session, canceled.TrainingOccurrenceId, trainer))
        {
            yield return Former(canceled.TrainingOccurrenceId, canceled.Schedule, Trainer, ExportedCommitmentDto.Canceled);
        }
    }

    // Without a date there is nothing to miss yet, so a class that awaits one says that first.
    private static string Standing(Slot slot, PersonalCalendarEntryDto entry) => (slot.Pending, entry.OnBreak) switch
    {
        (true, _) => ExportedCommitmentDto.AwaitingNewDate,
        (_, true) => ExportedCommitmentDto.OnBreak,
        _ => ExportedCommitmentDto.Held
    };

    private static bool WasToTeach(TrainingSession session, TrainingOccurrenceId occurrence, TrainerId? trainer)
        => trainer is not null && (session.TrainerId == trainer || session.Replacements.Any(invitation =>
            invitation.CandidateId == trainer && invitation.Outcome == TrainerReplacement.Accepted
            && invitation.Selection.Contains(occurrence)));

    // No seat, mode or city: a commitment that is over sends nobody anywhere.
    private static ExportedCommitmentDto Former(TrainingOccurrenceId occurrence, OccurrenceSchedule schedule, string role, string standing)
        => new(occurrence.Value, TrainingTitle: null, role, standing, Seat: null, Mode: null, City: null, IsReplacement: false,
            schedule.StartsAt, schedule.EndsAt);

    // Only the longest-running earlier appointment can be the first to expose a new overlap.
    // Other earlier appointments still in progress already overlap that one.
    private static void MarkOverlaps(List<PersonalCalendarEntryDto> entries)
    {
        var longest = 0;
        for (var index = 1; index < entries.Count && entries[index].StartsAt.HasValue; index++)
        {
            if (entries[index].StartsAt < entries[longest].EndsAt)
            {
                entries[index] = entries[index] with { Overlaps = true };
                entries[longest] = entries[longest] with { Overlaps = true };
            }

            if (entries[index].EndsAt > entries[longest].EndsAt)
            {
                longest = index;
            }
        }
    }

    // The enrollment warning's own rule, over the same order (ENR-60, USR-17).
    private static void MarkShortTrips(List<PersonalCalendarEntryDto> entries, Dictionary<Guid, Slot> slots)
    {
        for (var index = 1; index < entries.Count && entries[index].StartsAt.HasValue; index++)
        {
            if (MemberCommitments.IsShortTrip(Held(entries[index - 1]), Held(entries[index])))
            {
                entries[index - 1] = entries[index - 1] with { ShortTrip = true };
                entries[index] = entries[index] with { ShortTrip = true };
            }
        }

        (OccurrenceSchedule Schedule, TrainingLocation? Location) Held(PersonalCalendarEntryDto entry)
        {
            var slot = slots[entry.TrainingOccurrenceId];
            return (slot.Occurrence.Schedule, entry.Seat == DeliveryChoice.Remote.Name ? null : slot.Location);
        }
    }

    // The classes of other sessions the member holds or missed a place in, and those they confirmed and then lost.
    private sealed record MakeUpPlaces(Dictionary<TrainingOccurrenceId, GuestPlace> Held, HashSet<TrainingOccurrenceId> Lost)
    {
        public bool WasTheirs(TrainingOccurrenceId occurrence) => Held.ContainsKey(occurrence) || Lost.Contains(occurrence);
    }

    private sealed record GuestPlace(Enrollment Enrollment, TrainingSessionId Session, DeliveryChoice Seat);

    private sealed record Slot(
        TrainingSessionId Session, TrainingId Training, TrainerId Responsible, DeliveryConfiguration? Delivery,
        SessionCancellation? Cancellation, TrainingOccurrence Occurrence,
        bool Pending, DateTimeOffset Start, DateTimeOffset End)
    {
        // An occurrence held elsewhere takes its members and its trainer there (ADR 0195).
        public TrainingLocation? Location => Delivery?.At(Occurrence.ReplacementVenue).Location;

        // A class given before its session was canceled stays in the history.
        public bool IsCalledOff => Cancellation is not null && (Pending || Start >= Cancellation.CanceledAt);

        public IEnumerable<PersonalCalendarEntryDto> For(Enrollment? enrollment, TrainerId? trainer, GuestPlace? guest)
        {
            if (IsCalledOff)
            {
                yield break;
            }

            if (enrollment is not null && !enrollment.HasDeclined(Occurrence.Id) && CameBeforeTheEndOf(enrollment))
            {
                yield return Entry(enrollment);
            }

            if (guest is not null && CameBeforeTheEndOf(guest.Enrollment))
            {
                yield return Entry(guest.Enrollment, guest.Seat) with { IsMakeUp = true };
            }

            // An unanswered invitation leaves the current assignment in place.
            if (trainer == (Occurrence.ReplacementTrainerId ?? Responsible))
            {
                yield return Entry(null);
            }
        }

        // An enrollment that ended keeps the classes that had started by then, its make-up class included.
        private bool CameBeforeTheEndOf(Enrollment enrollment)
            => (enrollment.ExcludedAt is null || (!Pending && Start < enrollment.ExcludedAt))
               && (enrollment.LeftAt is null || (!Pending && Start <= enrollment.LeftAt))
               && (enrollment.CanceledAt is null || (!Pending && Start < enrollment.CanceledAt));

        private PersonalCalendarEntryDto Entry(Enrollment? enrollment, DeliveryChoice? guestSeat = null)
        {
            var seat = guestSeat ?? enrollment?.SeatHeldOn(Occurrence.Id);
            return new PersonalCalendarEntryDto(
                TrainingSessionId: Session.Value,
                TrainingOccurrenceId: Occurrence.Id.Value,
                EnrollmentId: enrollment?.Id.Value,
                TrainingTitle: enrollment?.AgreedTitle?.Value,
                Role: enrollment is null ? Trainer : Participant,
                Seat: seat?.Name,
                Mode: Delivery?.Mode.Name,
                City: seat == DeliveryChoice.Remote ? null : Location?.Address.City,
                IsReplacement: Occurrence.ReplacementTrainerId is not null,
                StartsAt: Pending ? null : Start,
                EndsAt: Pending ? null : End,
                Overlaps: false,
                ShortTrip: false,
                OnBreak: enrollment?.IsOnBreakFor(Occurrence.Id) == true);
        }
    }
}
