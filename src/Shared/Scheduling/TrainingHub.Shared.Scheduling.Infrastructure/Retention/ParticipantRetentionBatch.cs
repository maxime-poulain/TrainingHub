using Microsoft.EntityFrameworkCore;
using TrainingHub.Shared.Scheduling.Domain;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.AttendanceSheetAggregate;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.EnrollmentAggregate;
using TrainingHub.Shared.Scheduling.Infrastructure.Queries;
using TrainingHub.Shared.Scheduling.Infrastructure.ThirdParty.EfCore;

namespace TrainingHub.Shared.Scheduling.Infrastructure.Retention;

/// <summary>Review one stable page of attendance sheets or refused enrollments in a fresh scope.</summary>
public sealed class ParticipantRetentionBatch(
    SchedulingDbContext context,
    IAttendanceSheetRepository sheets,
    IEnrollmentRepository enrollments,
    ISchedulingUnitOfWork unitOfWork)
{
    /// <summary>Count retained enrollment evidence after operational access ends, including held sessions.</summary>
    public Task<int> CountRetainedEnrollmentsAsync(DateTimeOffset now, CancellationToken cancellationToken = default)
        => context.CountExpiredEnrollmentsAsync(now, cancellationToken);

    /// <summary>Count expired documents and optionally clear them in a single optimistic commit.</summary>
    public async Task<(int Scanned, int Due, int Reminders)> ProcessAsync(
        DateTimeOffset now, ParticipantRetentionOptions settings, int offset,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(settings);

        // A rescheduled occurrence can have an interruption earlier than its current schedule.
        // Keep the candidate set independent of the columns changed by a pass.
        var page = await context.AttendanceSheets.AsTracking()
            .OrderBy(sheet => sheet.Id)
            .Skip(offset).Take(settings.BatchSize)
            .ToListAsync(cancellationToken);
        var available = page.Where(sheet => !settings.HeldSessionIds.Contains(sheet.TrainingSessionId.Value)).ToList();
        var due = available.Where(sheet => ParticipantRetention.NeedsCleanup(sheet, now)).ToList();
        var expiredOccurrences = available
            .Where(sheet => ParticipantRetention.AttendanceExpired(sheet.Schedule.EndsAt, sheet.Outcome, now))
            .Select(sheet => sheet.TrainingOccurrenceId).ToArray();

        var reminders = context.OccurrenceReminders.Where(row => expiredOccurrences.Contains(row.TrainingOccurrenceId));
        var reminderCount = expiredOccurrences.Length == 0 ? 0 : await reminders.CountAsync(cancellationToken);
        if (!settings.ReportOnly && (due.Count > 0 || reminderCount > 0))
        {
            foreach (var sheet in due)
            {
                sheet.RemoveExpiredData(now).Switch(
                    () => sheets.Update(sheet),
                    _ => throw new InvalidOperationException("The attendance sheet refused retention cleanup."));
            }

            if (reminderCount > 0)
            {
                context.OccurrenceReminders.RemoveRange(await reminders.ToListAsync(cancellationToken));
            }

            await unitOfWork.SaveChangesAsync(cancellationToken);
        }

        return (page.Count, due.Count, reminderCount);
    }

    /// <summary>Expire confidential reasons without deleting enrollment or refund evidence.</summary>
    public async Task<(int Scanned, int Due)> ProcessRefusalsAsync(
        DateTimeOffset now, ParticipantRetentionOptions settings, int offset,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(settings);

        // RefusedAt stays in place after cleanup, so this pass cannot skip a row on the next page.
        var page = await context.Enrollments.AsTracking()
            .Where(enrollment => enrollment.RefusedAt != null)
            .OrderBy(enrollment => enrollment.Id)
            .Skip(offset).Take(settings.BatchSize)
            .ToListAsync(cancellationToken);
        var due = page.Where(enrollment => enrollment.RefusalMotive is not null
            && !settings.HeldSessionIds.Contains(enrollment.TrainingSessionId.Value)
            && ParticipantRetention.RefusalExpired(enrollment.RefusedAt!.Value, now)).ToList();

        if (!settings.ReportOnly && due.Count > 0)
        {
            foreach (var enrollment in due)
            {
                enrollment.RemoveExpiredRefusalMotive(now).Switch(
                    () => enrollments.Update(enrollment),
                    _ => throw new InvalidOperationException("The enrollment refused retention cleanup."));
            }

            await unitOfWork.SaveChangesAsync(cancellationToken);
        }

        return (page.Count, due.Count);
    }
}
