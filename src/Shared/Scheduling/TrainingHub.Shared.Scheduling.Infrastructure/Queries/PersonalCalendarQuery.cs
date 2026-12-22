using Microsoft.EntityFrameworkCore;
using TrainingHub.Shared.Application.Queries;
using TrainingHub.Shared.Common.Pagination;
using TrainingHub.Shared.Scheduling.Application.Dtos.PersonalCalendars;
using TrainingHub.Shared.Scheduling.Application.Projections;
using TrainingHub.Shared.Scheduling.Application.Queries;
using TrainingHub.Shared.Scheduling.Domain;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.EnrollmentAggregate;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.EnrollmentAggregate.ValueObjects;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.TrainingSessionAggregate;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.TrainingSessionAggregate.ValueObjects;
using TrainingHub.Shared.Scheduling.Infrastructure.ThirdParty.EfCore;

namespace TrainingHub.Shared.Scheduling.Infrastructure.Queries;

/// <summary>Merge attendance and teaching before paging so overlaps and short trips survive page boundaries.</summary>
public sealed class PersonalCalendarQuery(
    SchedulingDbContext context, ITrainingTitleQuery titles, TimeProvider clock)
    : IPersonalCalendarQuery
{
    /// <inheritdoc />
    public async Task<PagedResult<PersonalCalendarEntryDto>> GetAsync(ICurrentUserService caller, PageRequest paging, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(caller);
        ArgumentNullException.ThrowIfNull(paging);

        var participant = UserId.Create(caller.UserId);
        var trainer = caller.IsTrainer ? TrainerId.Create(caller.TrainerId) : null;
        var enrollments = await context.VisibleEnrollments(clock.GetUtcNow()).AsNoTracking()
            .Where(item => item.Participant == participant && (item.Status == EnrollmentStatus.Confirmed
                || item.Status == EnrollmentStatus.Canceled || item.Status == EnrollmentStatus.Excluded
                || item.Status == EnrollmentStatus.Left))
            .ToDictionaryAsync(item => item.TrainingSessionId, cancellationToken);

        var sessions = enrollments.Keys.ToList();
        if (sessions.Count == 0 && trainer is null)
        {
            return new([], paging.Page, paging.PageSize, 0);
        }

        var slots = await (from session in context.TrainingSessions.AsNoTracking()
                           where session.Status == TrainingSessionStatus.Published
                               || session.Status == TrainingSessionStatus.Completed
                               || session.Status == TrainingSessionStatus.Canceled
                           from slot in session.Occurrences
                           where sessions.Contains(session.Id)
                               || (trainer != null && (slot.ReplacementTrainerId == trainer
                                   || (slot.ReplacementTrainerId == null && session.TrainerId == trainer)))
                           select new Slot(session.Id, session.TrainingId, session.TrainerId, session.Delivery,
                               session.Cancellation, slot,
                               slot.PostponedAt != null, slot.Schedule.StartsAt, slot.Schedule.EndsAt))
            .ToListAsync(cancellationToken);

        var entries = slots.SelectMany(slot => slot.For(enrollments.GetValueOrDefault(slot.Session), trainer))
            .OrderBy(item => item.StartsAt ?? DateTimeOffset.MaxValue)
            .ThenBy(item => item.EndsAt)
            .ThenBy(item => item.TrainingOccurrenceId)
            .ThenBy(item => item.EnrollmentId)
            .ToList();

        var offset = (paging.Page - 1L) * paging.PageSize;
        if (offset >= entries.Count)
        {
            return new([], paging.Page, paging.PageSize, entries.Count);
        }

        MarkOverlaps(entries);
        MarkShortTrips(entries, slots.ToDictionary(slot => slot.Occurrence.Id.Value));
        var page = entries.Skip((int)offset).Take(paging.PageSize).ToList();
        var trainings = slots.DistinctBy(slot => slot.Session).ToDictionary(slot => slot.Session.Value, slot => slot.Training.Value);
        var names = await titles.FindTitlesAsync([.. page.Select(item => trainings[item.TrainingSessionId]).Distinct()], cancellationToken);
        return new(page.ConvertAll(item => item with
        {
            TrainingTitle = names.GetValueOrDefault(trainings[item.TrainingSessionId]) ?? item.TrainingTitle
        }), paging.Page, paging.PageSize, entries.Count);
    }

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

    private sealed record Slot(
        TrainingSessionId Session, TrainingId Training, TrainerId Responsible, DeliveryConfiguration? Delivery,
        SessionCancellation? Cancellation, TrainingOccurrence Occurrence,
        bool Pending, DateTimeOffset Start, DateTimeOffset End)
    {
        // An occurrence held elsewhere takes its members and its trainer there (ADR 0195).
        public TrainingLocation? Location => Delivery?.At(Occurrence.ReplacementVenue).Location;

        public IEnumerable<PersonalCalendarEntryDto> For(Enrollment? enrollment, TrainerId? trainer)
        {
            if (Cancellation is not null && (Pending || Start >= Cancellation.CanceledAt))
            {
                yield break;
            }

            if (enrollment is not null && !enrollment.HasDeclined(Occurrence.Id)
                && (enrollment.ExcludedAt is null || (!Pending && Start < enrollment.ExcludedAt))
                && (enrollment.LeftAt is null || (!Pending && Start <= enrollment.LeftAt)))
            {
                yield return Entry(enrollment);
            }

            // An unanswered invitation leaves the current assignment in place.
            if (trainer == (Occurrence.ReplacementTrainerId ?? Responsible))
            {
                yield return Entry(null);
            }
        }

        private PersonalCalendarEntryDto Entry(Enrollment? enrollment)
        {
            var seat = enrollment?.SeatHeldOn(Occurrence.Id);
            return new PersonalCalendarEntryDto(
                TrainingSessionId: Session.Value,
                TrainingOccurrenceId: Occurrence.Id.Value,
                EnrollmentId: enrollment?.Id.Value,
                TrainingTitle: enrollment?.AgreedTitle?.Value,
                Role: enrollment is null ? "Trainer" : "Participant",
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
