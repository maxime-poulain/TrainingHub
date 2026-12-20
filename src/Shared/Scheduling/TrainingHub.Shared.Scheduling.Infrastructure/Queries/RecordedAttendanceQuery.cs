using System.Runtime.CompilerServices;
using Microsoft.EntityFrameworkCore;
using TrainingHub.Shared.Scheduling.Application.Queries;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.AttendanceSheetAggregate.ValueObjects;
using TrainingHub.Shared.Scheduling.Infrastructure.ThirdParty.EfCore;
using TrainingHub.Shared.Scheduling.Infrastructure.ThirdParty.EfCore.Configurations;

namespace TrainingHub.Shared.Scheduling.Infrastructure.Queries;

/// <summary>Reads the same narrow projection for the layered repository and the CQRS handlers.</summary>
public static class RecordedAttendanceQuery
{
    /// <summary>Streams only marks recorded against the requested participants' own enrollments.</summary>
    public static async IAsyncEnumerable<RecordedAttendance> GetRecordedAsync(
        this SchedulingDbContext context,
        IReadOnlyCollection<UserId> participants,
        [EnumeratorCancellation] CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(context);
        ArgumentNullException.ThrowIfNull(participants);

        // A participant can have several enrollments in one session. Match the precise enrollment
        // inside the converted document before counting an occurrence or disclosing a participant.
        var candidates =
            from enrollment in context.Enrollments.AsNoTracking()
            where participants.Contains(enrollment.Participant)
            join sheet in context.AttendanceSheets.AsNoTracking()
                on enrollment.TrainingSessionId equals sheet.TrainingSessionId
            join session in context.TrainingSessions.AsNoTracking()
                on enrollment.TrainingSessionId equals session.Id
            orderby sheet.Schedule.StartsAt descending, sheet.TrainingOccurrenceId, enrollment.Id
            select new
            {
                enrollment.Participant,
                EnrollmentId = enrollment.Id,
                session.TrainingId,
                sheet.TrainingOccurrenceId,
                sheet.Schedule,
                sheet.Outcome,
                Entries = EF.Property<List<AttendanceEntry>>(sheet, AttendanceSheetConfiguration.EntriesField)
            };

        await foreach (var row in candidates.AsAsyncEnumerable().WithCancellation(cancellationToken).ConfigureAwait(false))
        {
            var entry = row.Entries.Find(line => line.EnrollmentId == row.EnrollmentId);
            if (entry is null || entry.Mark == AttendanceMark.NotRecorded)
            {
                continue;
            }

            yield return new RecordedAttendance
            {
                Participant = row.Participant,
                TrainingId = row.TrainingId,
                TrainingOccurrenceId = row.TrainingOccurrenceId,
                EnrollmentId = row.EnrollmentId,
                Schedule = row.Schedule,
                Outcome = row.Outcome,
                Mark = entry.Mark
            };
        }
    }

    /// <summary>Read a Brussels day of outcomes, without loading entries or handling private notes.</summary>
    public static async IAsyncEnumerable<RecordedTeaching> GetTeachingAsync(
        this SchedulingDbContext context, DateOnly day, [EnumeratorCancellation] CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(context);
        if (day == DateOnly.MaxValue)
        {
            yield break;
        }

        // Resolve both midnights independently because a daylight saving transition changes the day's length.
        var start = Midnight(day);
        var end = Midnight(day.AddDays(1));
        var candidates =
            from sheet in context.AttendanceSheets.AsNoTracking()
            where sheet.Schedule.StartsAt >= start && sheet.Schedule.StartsAt < end && sheet.Outcome != null
            join session in context.TrainingSessions.AsNoTracking() on sheet.TrainingSessionId equals session.Id
            orderby sheet.Schedule.StartsAt, sheet.TrainingOccurrenceId
            select new { session.TrainingId, sheet.TrainingSessionId, sheet.TrainingOccurrenceId, sheet.Schedule, sheet.Outcome };

        await foreach (var row in candidates.AsAsyncEnumerable().WithCancellation(cancellationToken).ConfigureAwait(false))
        {
            if (row.Outcome is { CanCorrectTaughtMinutes: true } outcome)
            {
                yield return new RecordedTeaching(row.TrainingId, row.TrainingSessionId, row.TrainingOccurrenceId,
                    row.Schedule, outcome.Kind, outcome.TaughtMinutes);
            }
        }
    }

    private static DateTimeOffset Midnight(DateOnly day) =>
        TimeZoneInfo.ConvertTimeToUtc(day.ToDateTime(TimeOnly.MinValue), TimeZoneInfo.FindSystemTimeZoneById("Europe/Brussels"));
}
