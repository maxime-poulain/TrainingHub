using Microsoft.EntityFrameworkCore;
using TrainingHub.Shared.Scheduling.Domain;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.EnrollmentAggregate;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.EnrollmentAggregate.ValueObjects;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.TrainingSessionAggregate;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.TrainingSessionAggregate.ValueObjects;
using TrainingHub.Shared.Scheduling.Infrastructure.ThirdParty.EfCore;
using TrainingHub.Shared.Scheduling.Infrastructure.ThirdParty.EfCore.Configurations;

namespace TrainingHub.Shared.Scheduling.Infrastructure.Queries;

/// <summary>Apply retention before counting and paging either public enrollment list.</summary>
public static class EnrollmentVisibility
{
    /// <summary>Keep the internal repository and financial evidence independent of display expiry.</summary>
    public static IQueryable<Enrollment> VisibleEnrollments(this SchedulingDbContext context, DateTimeOffset now)
        => ByExpiry(context, now, expired: false);

    // Keep identifiers out of the report. One enrollment contributes at most one row,
    // even when a session has several occurrences or the enrollment holds multiple supporting records.
    internal static Task<int> CountExpiredEnrollmentsAsync(
        this SchedulingDbContext context, DateTimeOffset now, CancellationToken cancellationToken)
        => ByExpiry(context, now, expired: true).CountAsync(cancellationToken);

    // RET-04: the enrollments whose window closed at least 31 days ago (ADR 0184). Expired at the instant
    // 31 days earlier is due now, with RET-01's leap-day rule, while RET-01 still hides them at 24 months.
    internal static IQueryable<EnrollmentEnd> UnlinkingDueEnrollments(this SchedulingDbContext context, DateTimeOffset now)
        => DatedByExpiry(context, now.AddDays(-ParticipantRetention.UnlinkingGraceDays), expired: true);

    // Neither visible nor expired: nothing says when these ended, so they wait for a person to review them.
    internal static Task<int> CountUndatedEnrollmentsAsync(this SchedulingDbContext context, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(context);

        return Ends(context).CountAsync(row => row.End == null, cancellationToken);
    }

    // The instant each enrollment ended, or null when nothing says: no ending of its own and no occurrence.
    private static IQueryable<EnrollmentEnd> Ends(SchedulingDbContext context)
        => from enrollment in context.Enrollments
           select new EnrollmentEnd
           {
               Enrollment = enrollment,
               DatesPending = enrollment.Status == EnrollmentStatus.Confirmed &&
                   context.TrainingSessions.Any(session => session.Id == enrollment.TrainingSessionId &&
                       session.Status == TrainingSessionStatus.Published &&
                       session.Occurrences.Any(day => day.PostponedAt != null)),
               End = enrollment.WithdrawnAt ?? enrollment.RefusedAt ?? enrollment.CanceledAt ?? enrollment.ExcludedAt ??
                   context.Set<TrainingOccurrence>()
                       .Where(occurrence => EF.Property<TrainingSessionId>(occurrence, TrainingSessionConfiguration.OccurrenceForeignKey)
                           == enrollment.TrainingSessionId)
                       .OrderByDescending(occurrence => occurrence.Schedule.EndsAt)
                       .Select(occurrence => (DateTimeOffset?)occurrence.Schedule.EndsAt)
                       .FirstOrDefault(),
           };

    private static IQueryable<Enrollment> ByExpiry(SchedulingDbContext context, DateTimeOffset now, bool expired)
        => DatedByExpiry(context, now, expired).Select(row => row.Enrollment);

    private static IQueryable<EnrollmentEnd> DatedByExpiry(SchedulingDbContext context, DateTimeOffset now, bool expired)
    {
        ArgumentNullException.ThrowIfNull(context);

        // An obsolete slot cannot start the retention window of a seat still held.
        var dated = expired ? Ends(context).Where(row => !row.DatesPending) : Ends(context);

        // Compare columns to UTC constants so both SQL Server and SQLite can evaluate the query.
        var utc = now.ToUniversalTime();
        var cutoff = utc.AddMonths(-ParticipantRetention.EnrollmentMonths);
        if (utc.Day > cutoff.Day)
        {
            // On February 29, every February 28 anniversary has already passed.
            // Subtracting months alone would bring later times on February 28 back into view.
            cutoff = new DateTimeOffset(cutoff.Date.AddDays(1), TimeSpan.Zero).AddTicks(-1);
        }

        // Compare both sides explicitly. A missing end cannot establish either status.
        // February 28 and 29 can both expire on February 28, each at its own time of day.
        // Simply subtracting months would show the leap day's records for an extra day.
        if (cutoff is { Month: 2, Day: 28 } && DateTime.IsLeapYear(cutoff.Year)
            && !DateTime.IsLeapYear(utc.Year))
        {
            var leapStart = new DateTimeOffset(cutoff.Year, 2, 29, 0, 0, 0, TimeSpan.Zero);
            var leapCutoff = cutoff.AddDays(1);
            dated = expired
                ? dated.Where(row => row.End <= cutoff || (row.End >= leapStart && row.End <= leapCutoff))
                : dated.Where(row => row.DatesPending || (row.End > cutoff && (row.End < leapStart || row.End > leapCutoff)));
        }
        else
        {
            dated = expired ? dated.Where(row => row.End <= cutoff) : dated.Where(row => row.DatesPending || row.End > cutoff);
        }

        return dated;
    }

    internal sealed class EnrollmentEnd
    {
        public required Enrollment Enrollment { get; init; }

        public bool DatesPending { get; init; }

        public DateTimeOffset? End { get; init; }
    }
}
