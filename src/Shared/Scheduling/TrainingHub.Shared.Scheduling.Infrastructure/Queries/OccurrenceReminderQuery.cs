using Microsoft.EntityFrameworkCore;
using TrainingHub.Shared.Scheduling.Application.Projections;
using TrainingHub.Shared.Scheduling.Application.Queries;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.EnrollmentAggregate;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.EnrollmentAggregate.ValueObjects;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.TrainingSessionAggregate;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.TrainingSessionAggregate.ValueObjects;
using TrainingHub.Shared.Scheduling.Infrastructure.ThirdParty.EfCore;

namespace TrainingHub.Shared.Scheduling.Infrastructure.Queries;

/// <summary>
/// Answers what a reminder says of an occurrence, from Scheduling's own tables (ADR 0140).
/// </summary>
public sealed class OccurrenceReminderQuery(SchedulingDbContext schedulingDbContext) : IOccurrenceReminderQuery
{
    /// <inheritdoc />
    public async Task<OccurrenceReminderDto?> GetByEnrollmentIdAsync(
        Guid enrollmentId,
        Guid trainingOccurrenceId,
        CancellationToken cancellationToken = default)
    {
        var id = EnrollmentId.Create(enrollmentId);

        var enrollment = await schedulingDbContext.Enrollments
            .AsNoTracking()
            .SingleOrDefaultAsync(
                candidate => candidate.Id == id && candidate.Status == EnrollmentStatus.Confirmed, cancellationToken)
            .ConfigureAwait(false);

        if (enrollment is null)
        {
            return null;
        }

        var session = await schedulingDbContext.TrainingSessions
            .AsNoTracking()
            .SingleOrDefaultAsync(candidate => candidate.Id == enrollment.TrainingSessionId, cancellationToken)
            .ConfigureAwait(false);

        if (session?.Occurrences.Any(candidate => candidate.Id.Value == trainingOccurrenceId) != true)
        {
            return await MakeUpAsync(id, TrainingOccurrenceId.Create(trainingOccurrenceId), cancellationToken).ConfigureAwait(false);
        }

        if (session.Status != TrainingSessionStatus.Published)
        {
            return null;
        }

        // The occurrences in the order they take place, so the reminder can say which one
        // this is among those the participant still attends (ADR 0196). A break approved since the
        // reminder was staged leaves nothing to remind of (ADR 0199).
        var occurrences = session.Occurrences.Where(candidate => enrollment.SeatExpectedOn(candidate.Id) is not null)
            .OrderBy(candidate => candidate.Schedule.StartsAt).ToList();
        var index = occurrences.FindIndex(candidate => candidate.Id.Value == trainingOccurrenceId);

        if (index < 0 || occurrences[index].NeedsReplacement)
        {
            return null;
        }

        // The seat held for that occurrence, which a participant may have changed for it alone (ADR 0142).
        var seat = enrollment.SeatHeldOn(occurrences[index].Id)!.Name;

        return new OccurrenceReminderDto(
            occurrences[index].Schedule.StartsAt,
            occurrences[index].Schedule.EndsAt,
            index + 1,
            occurrences.Count,
            seat,
            SessionAccess.For(enrollment.Status.Name, [seat], SessionAccess.Of(session.Delivery?.At(occurrences[index].ReplacementVenue))));
    }

    // A class of another session, booked to make up one of this enrollment: that date's way in alone (ADR 0200).
    private async Task<OccurrenceReminderDto?> MakeUpAsync(
        EnrollmentId enrollmentId, TrainingOccurrenceId occurrenceId, CancellationToken cancellationToken)
    {
        var guest = await Appointments.Guests(schedulingDbContext)
            .Where(candidate => candidate.Enrollment.Id == enrollmentId && candidate.Day.Id == occurrenceId && !candidate.Day.NeedsReplacement)
            .Select(candidate => new { candidate.Seat, candidate.Day, candidate.Session.Delivery })
            .SingleOrDefaultAsync(cancellationToken)
            .ConfigureAwait(false);

        return guest is null
            ? null
            : new OccurrenceReminderDto(guest.Day.Schedule.StartsAt, guest.Day.Schedule.EndsAt, 1, 1, guest.Seat.Name,
                SessionAccess.For(EnrollmentStatus.Confirmed.Name, [guest.Seat.Name],
                    SessionAccess.Of(guest.Delivery?.At(guest.Day.ReplacementVenue))));
    }
}
