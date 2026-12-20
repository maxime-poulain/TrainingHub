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
}
