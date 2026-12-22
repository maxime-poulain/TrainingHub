using Microsoft.EntityFrameworkCore;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.EnrollmentAggregate.ValueObjects;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.TrainingSessionAggregate;
using TrainingHub.Shared.Scheduling.Infrastructure.ThirdParty.EfCore;

namespace TrainingHub.Shared.Scheduling.Infrastructure.Queries;

/// <summary>Counts replies across the whole roster, independent of the page on screen.</summary>
public static class ReconfirmationCounts
{
    /// <summary>Counts only current holders. Silence and replies to a superseded revision are pending.</summary>
    public static async Task<(int Reconfirmed, int Pending)> CountRepliesAsync(
        this SchedulingDbContext context, TrainingSessionId sessionId, FirstScheduleId scheduleId, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(context);

        var counts = await context.Enrollments
            .Where(item => item.TrainingSessionId == sessionId && item.Status == EnrollmentStatus.Confirmed)
            .GroupBy(item => item.TrainingSessionId)
            .Select(group => new { Total = group.Count(), Replies = group.Count(item => item.ReconfirmedScheduleId == scheduleId) })
            .SingleOrDefaultAsync(cancellationToken);

        return counts is null ? default : (counts.Replies, counts.Total - counts.Replies);
    }
}
