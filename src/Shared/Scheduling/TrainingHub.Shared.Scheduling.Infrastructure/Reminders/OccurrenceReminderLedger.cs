using Microsoft.EntityFrameworkCore;
using TrainingHub.Shared.Scheduling.Application.Reminders;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.EnrollmentAggregate;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.EnrollmentAggregate.ValueObjects;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.TrainingSessionAggregate;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.TrainingSessionAggregate.ValueObjects;
using TrainingHub.Shared.Scheduling.Infrastructure.ThirdParty.EfCore;
using TrainingHub.Shared.Scheduling.Infrastructure.ThirdParty.EfCore.Configurations;

namespace TrainingHub.Shared.Scheduling.Infrastructure.Reminders;

/// <summary>
/// The reminder ledger over Scheduling's own tables (ADR 0140).
/// </summary>
/// <remarks>
/// It writes through the context Scheduling's unit of work saves, so a line is committed with the
/// fact staged beside it, or not at all.
/// </remarks>
public sealed class OccurrenceReminderLedger(SchedulingDbContext schedulingDbContext) : IOccurrenceReminderLedger
{
    /// <inheritdoc />
    public async Task<IReadOnlyList<DueOccurrenceReminder>> GetDueAsync(
        DateTimeOffset now,
        DateTimeOffset until,
        int count,
        CancellationToken cancellationToken = default)
    {
        // The status, the start and the ledger are columns, so the owed set is found by the
        // database, earliest start first. Whether a reminder is sent or waived is left to the
        // batch, which settles every one it is handed either way, so none comes back. The history
        // of an occurrence's reschedules is one document, read whole and dated here.
        var due =
            from session in schedulingDbContext.TrainingSessions
            where session.Status == TrainingSessionStatus.Published
            from occurrence in session.Occurrences
            where !occurrence.NeedsReplacement && occurrence.Schedule.StartsAt > now && occurrence.Schedule.StartsAt <= until
            join enrollment in schedulingDbContext.Enrollments on session.Id equals enrollment.TrainingSessionId
            where enrollment.Status == EnrollmentStatus.Confirmed
                  && !schedulingDbContext.OccurrenceReminders.Any(reminder =>
                      reminder.EnrollmentId == enrollment.Id
                      && reminder.TrainingOccurrenceId == occurrence.Id
                      && reminder.StartsAt == occurrence.Schedule.StartsAt)
            orderby occurrence.Schedule.StartsAt, enrollment.Id
            select new
            {
                EnrollmentId = enrollment.Id,
                SessionId = session.Id,
                OccurrenceId = occurrence.Id,
                session.TrainingId,
                TrainerId = occurrence.ReplacementTrainerId ?? session.TrainerId,
                enrollment.Participant,
                occurrence.Schedule.StartsAt,
                enrollment.EnrolledAt,
                Declined = EF.Property<List<DeclinedOccurrence>>(enrollment, EnrollmentConfiguration.DeclinedOccurrencesField),
                Reschedules = EF.Property<List<OccurrenceReschedule>>(occurrence, TrainingOccurrenceConfiguration.ReschedulesField)
            };

        var rows = await due
            .AsNoTracking()
            .Take(count)
            .ToListAsync(cancellationToken)
            .ConfigureAwait(false);

        return rows.ConvertAll(row => new DueOccurrenceReminder(
            row.EnrollmentId.Value,
            row.SessionId.Value,
            row.OccurrenceId.Value,
            row.TrainingId.Value,
            row.TrainerId.Value,
            row.Participant.Value,
            row.StartsAt,
            row.EnrolledAt,
            row.Reschedules.Count == 0 ? null : row.Reschedules.Max(reschedule => reschedule.RescheduledAt),
            row.Declined.Exists(declined => declined.TrainingOccurrenceId == row.OccurrenceId)));
    }

    /// <inheritdoc />
    public void Record(DueOccurrenceReminder reminder, bool waived, DateTimeOffset now)
    {
        ArgumentNullException.ThrowIfNull(reminder);

        schedulingDbContext.OccurrenceReminders.Add(new OccurrenceReminder(
            EnrollmentId.Create(reminder.EnrollmentId),
            TrainingOccurrenceId.Create(reminder.TrainingOccurrenceId),
            reminder.StartsAt,
            waived,
            now));
    }
}
