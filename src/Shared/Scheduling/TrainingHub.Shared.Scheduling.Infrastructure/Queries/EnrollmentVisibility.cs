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
        var cutoff = now.ToUniversalTime().AddMonths(-ParticipantRetention.EnrollmentMonths);
        var dated =
            from enrollment in context.Enrollments
            let end = enrollment.WithdrawnAt ?? enrollment.CanceledAt ??
                context.Set<TrainingOccurrence>()
                    .Where(day => EF.Property<TrainingSessionId>(day, TrainingSessionConfiguration.OccurrenceForeignKey)
                        == enrollment.TrainingSessionId)
                    .OrderByDescending(day => day.Schedule.EndsAt)
                    .Select(day => (DateTimeOffset?)day.Schedule.EndsAt)
                    .FirstOrDefault()
            where end > cutoff
            select new { Enrollment = enrollment, End = end };

        // February 28 and 29 can both expire on February 28, each at its own time of day.
        // Simply subtracting months would show the leap day's records for an extra day.
        if (cutoff is { Month: 2, Day: 28 } && DateTime.IsLeapYear(cutoff.Year)
            && !DateTime.IsLeapYear(now.UtcDateTime.Year))
        {
            var leapStart = new DateTimeOffset(cutoff.Year, 2, 29, 0, 0, 0, TimeSpan.Zero);
            var leapCutoff = cutoff.AddDays(1);
            dated = dated.Where(row => row.End < leapStart || row.End > leapCutoff);
        }

        return dated.Select(row => row.Enrollment);
    }
}
