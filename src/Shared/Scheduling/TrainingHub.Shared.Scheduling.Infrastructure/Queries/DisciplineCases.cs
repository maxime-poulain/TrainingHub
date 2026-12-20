using Microsoft.EntityFrameworkCore;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.EnrollmentAggregate;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.EnrollmentAggregate.ValueObjects;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.TrainingSessionAggregate.ValueObjects;
using TrainingHub.Shared.Scheduling.Infrastructure.ThirdParty.EfCore;

namespace TrainingHub.Shared.Scheduling.Infrastructure.Queries;

/// <summary>Limit administration to the selected member's retained sessions, including completed sessions.</summary>
public static class DisciplineCases
{
    /// <summary>Apply retention and scope before counting or paging. Evaluate interrupted starts after loading.</summary>
    public static IQueryable<Enrollment> ForDiscipline(
        this SchedulingDbContext context, UserId participant, DateTimeOffset now)
    {
        ArgumentNullException.ThrowIfNull(context);

        return context.VisibleEnrollments(now).AsNoTracking()
            .Where(item => item.Participant == participant
                && (item.Status == EnrollmentStatus.Confirmed || item.Status == EnrollmentStatus.Excluded)
                && context.TrainingSessions.Any(session => session.Id == item.TrainingSessionId
                    && (item.Status == EnrollmentStatus.Excluded
                        || session.Status == TrainingSessionStatus.Published
                        || session.Status == TrainingSessionStatus.Completed)));
    }
}
