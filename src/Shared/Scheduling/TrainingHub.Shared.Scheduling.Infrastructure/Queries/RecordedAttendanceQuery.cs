using System.Runtime.CompilerServices;
using Microsoft.EntityFrameworkCore;
using TrainingHub.Shared.Scheduling.Application.Queries;
using TrainingHub.Shared.Scheduling.Domain;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.AttendanceSheetAggregate.ValueObjects;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.EnrollmentAggregate.ValueObjects;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.TrainingSessionAggregate.ValueObjects;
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
        // A guest is marked on the sheet of another session, under the same enrollment (ADR 0200).
        var candidates =
            from enrollment in context.Enrollments.AsNoTracking()
            where participants.Contains(enrollment.Participant)
            from sheet in context.AttendanceSheets.AsNoTracking()
            where sheet.TrainingSessionId == enrollment.TrainingSessionId
                || context.MakeUps.Any(makeUp => makeUp.EnrollmentId == enrollment.Id
                    && makeUp.Host!.TrainingOccurrenceId == sheet.TrainingOccurrenceId)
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
                Times = entry.Times,
                AttendedMinutes = entry.AttendedMinutes(row.Schedule, row.Outcome),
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

    /// <summary>Read the current schedule and declarations without loading any attendance sheet.</summary>
    public static async IAsyncEnumerable<PendingAbsence> GetPendingAbsencesAsync(
        this SchedulingDbContext context, DateTimeOffset now, [EnumeratorCancellation] CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(context);
        var cutoff = now - AttendanceMark.RecordingPeriod;
        var candidates =
            from enrollment in context.Enrollments.AsNoTracking()
            where enrollment.Status == EnrollmentStatus.Confirmed
            join session in context.TrainingSessions.AsNoTracking() on enrollment.TrainingSessionId equals session.Id
            where session.Status == TrainingSessionStatus.Published || session.Status == TrainingSessionStatus.Completed
            from day in session.Occurrences
            where day.PostponedAt == null && day.Schedule.EndsAt > cutoff
            orderby day.Schedule.EndsAt, day.Id, enrollment.Id
            select new
            {
                SessionId = session.Id,
                OccurrenceId = day.Id,
                day.Schedule,
                EnrollmentId = enrollment.Id,
                enrollment.Participant,
                Reports = EF.Property<List<AbsenceReport>>(enrollment, EnrollmentConfiguration.AbsenceReportsField)
            };

        await foreach (var row in candidates.AsAsyncEnumerable().WithCancellation(cancellationToken).ConfigureAwait(false))
        {
            var report = row.Reports.Find(item => item.TrainingOccurrenceId == row.OccurrenceId);
            if (report is not null && report.CanReview(row.Schedule.EndsAt, now))
            {
                yield return new PendingAbsence(row.SessionId, row.OccurrenceId, row.Schedule, row.EnrollmentId,
                    row.Participant, report.ReportedAt);
            }
        }
    }

    /// <summary>Return only unresolved requests, in occurrence and enrollment order.</summary>
    public static async IAsyncEnumerable<PendingReview> GetPendingReviewsAsync(
        this SchedulingDbContext context, DateTimeOffset now, [EnumeratorCancellation] CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(context);
        // Keep the cutoff conservative across month ends. The exact anniversary is checked below.
        var cutoff = now.AddMonths(-ParticipantRetention.AttendanceMonths).AddDays(-3);
        var candidates =
            from sheet in context.AttendanceSheets.AsNoTracking()
            where sheet.Schedule.EndsAt > cutoff
            orderby sheet.Schedule.StartsAt, sheet.TrainingOccurrenceId
            select new
            {
                sheet.TrainingOccurrenceId,
                sheet.Schedule,
                sheet.Outcome,
                Reviews = EF.Property<List<AttendanceReview>>(sheet, AttendanceSheetConfiguration.ReviewsField),
                Entries = EF.Property<List<AttendanceEntry>>(sheet, AttendanceSheetConfiguration.EntriesField)
            };

        await foreach (var row in candidates.AsAsyncEnumerable().WithCancellation(cancellationToken).ConfigureAwait(false))
        {
            if (ParticipantRetention.AttendanceExpired(row.Schedule.EndsAt, row.Outcome, now))
            {
                continue;
            }

            foreach (var review in row.Reviews.Where(item => !item.Accepted.HasValue).OrderBy(item => item.EnrollmentId.Value))
            {
                var entry = row.Entries.Single(item => item.EnrollmentId == review.EnrollmentId);
                var current = entry.Mark;
                var canCorrect = current == AttendanceMark.NotRecorded
                    ? AttendanceMark.CanSupplyOnReview(row.Schedule, row.Outcome, now)
                    : AttendanceMark.CanCorrectAsAdministrator(row.Schedule, row.Outcome, now);
                yield return new PendingReview(row.TrainingOccurrenceId, row.Schedule.StartsAt, review, current,
                    current == review.Requested || canCorrect, entry.Corrections.Count);
            }
        }
    }
}
