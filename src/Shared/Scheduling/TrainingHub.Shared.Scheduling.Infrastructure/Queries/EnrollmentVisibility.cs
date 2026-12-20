using Microsoft.EntityFrameworkCore;
using TrainingHub.Shared.Scheduling.Domain;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.EnrollmentAggregate;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.TrainingSessionAggregate;
using TrainingHub.Shared.Scheduling.Infrastructure.ThirdParty.EfCore;
using TrainingHub.Shared.Scheduling.Infrastructure.ThirdParty.EfCore.Configurations;

namespace TrainingHub.Shared.Scheduling.Infrastructure.Queries;

/// <summary>Apply retention before counting and paging either public enrollment list.</summary>
public static class EnrollmentVisibility
{
    /// <summary>Keep the internal repository and financial evidence independent of display expiry.</summary>
    public static IQueryable<Enrollment> VisibleEnrollments(this SchedulingDbContext context, DateTimeOffset now)
    {
        ArgumentNullException.ThrowIfNull(context);

        // Compare columns to UTC constants so both SQL Server and SQLite can evaluate the query.
        var utc = now.ToUniversalTime();
        var cutoff = utc.AddMonths(-ParticipantRetention.EnrollmentMonths);
        if (utc.Day > cutoff.Day)
        {
            // On February 29, every February 28 anniversary has already passed.
            // Subtracting months alone would bring later times on February 28 back into view.
            cutoff = new DateTimeOffset(cutoff.Date.AddDays(1), TimeSpan.Zero).AddTicks(-1);
        }

        var dated =
            from enrollment in context.Enrollments
            let end = enrollment.WithdrawnAt ?? enrollment.RefusedAt ?? enrollment.CanceledAt ?? enrollment.ExcludedAt ??
                context.Set<TrainingOccurrence>()
                    .Where(occurrence => EF.Property<TrainingSessionId>(occurrence, TrainingSessionConfiguration.OccurrenceForeignKey)
                        == enrollment.TrainingSessionId)
                    .OrderByDescending(occurrence => occurrence.Schedule.EndsAt)
                    .Select(occurrence => (DateTimeOffset?)occurrence.Schedule.EndsAt)
                    .FirstOrDefault()
            where end > cutoff
            select new { Enrollment = enrollment, End = end };

        // February 28 and 29 can both expire on February 28, each at its own time of day.
        // Simply subtracting months would show the leap day's records for an extra day.
        if (cutoff is { Month: 2, Day: 28 } && DateTime.IsLeapYear(cutoff.Year)
            && !DateTime.IsLeapYear(utc.Year))
        {
            var leapStart = new DateTimeOffset(cutoff.Year, 2, 29, 0, 0, 0, TimeSpan.Zero);
            var leapCutoff = cutoff.AddDays(1);
            dated = dated.Where(row => row.End < leapStart || row.End > leapCutoff);
        }

        return dated.Select(row => row.Enrollment);
    }
}
