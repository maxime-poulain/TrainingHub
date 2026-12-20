using Microsoft.EntityFrameworkCore;
using TrainingHub.Shared.Scheduling.Domain;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.AttendanceSheetAggregate;
using TrainingHub.Shared.Scheduling.Infrastructure.ThirdParty.EfCore;

namespace TrainingHub.Shared.Scheduling.Infrastructure.Retention;

/// <summary>Review one stable page of sheets, including their reminder ledger, in a fresh scope.</summary>
public sealed class ParticipantRetentionBatch(
    SchedulingDbContext context,
    IAttendanceSheetRepository sheets,
    ISchedulingUnitOfWork unitOfWork)
{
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
        var expiredDays = available
            .Where(sheet => ParticipantRetention.AttendanceExpired(sheet.Schedule.EndsAt, sheet.Outcome, now))
            .Select(sheet => sheet.TrainingOccurrenceId).ToArray();

        var reminders = context.OccurrenceReminders.Where(row => expiredDays.Contains(row.TrainingOccurrenceId));
        var reminderCount = expiredDays.Length == 0 ? 0 : await reminders.CountAsync(cancellationToken);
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
}
