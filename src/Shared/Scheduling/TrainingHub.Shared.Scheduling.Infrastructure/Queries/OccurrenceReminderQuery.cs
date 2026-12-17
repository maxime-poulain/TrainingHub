using Microsoft.EntityFrameworkCore;
using TrainingHub.Shared.Scheduling.Application.Projections;
using TrainingHub.Shared.Scheduling.Application.Queries;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.EnrollmentAggregate;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.EnrollmentAggregate.ValueObjects;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.TrainingSessionAggregate.ValueObjects;
using TrainingHub.Shared.Scheduling.Infrastructure.ThirdParty.EfCore;

namespace TrainingHub.Shared.Scheduling.Infrastructure.Queries;

/// <summary>
/// Answers what a reminder says of an occurrence, from Scheduling's own tables (ADR 0140).
/// </summary>
public sealed class OccurrenceReminderQuery(SchedulingDbContext schedulingDbContext) : IOccurrenceReminderQuery
{
    /// <inheritdoc />
    public async Task<OccurrenceReminderDto?> GetByEnrollmentIdAsync(
        Guid enrollmentId,
        Guid trainingOccurrenceId,
        CancellationToken cancellationToken = default)
    {
        var id = EnrollmentId.Create(enrollmentId);

        var enrollment = await schedulingDbContext.Enrollments
            .AsNoTracking()
            .Where(candidate => candidate.Id == id && candidate.Status == EnrollmentStatus.Confirmed)
            .Select(candidate => new { candidate.TrainingSessionId, candidate.Status, candidate.Seat })
            .SingleOrDefaultAsync(cancellationToken)
            .ConfigureAwait(false);

        if (enrollment is null)
        {
            return null;
        }

        var session = await schedulingDbContext.TrainingSessions
            .AsNoTracking()
            .SingleOrDefaultAsync(candidate => candidate.Id == enrollment.TrainingSessionId, cancellationToken)
            .ConfigureAwait(false);

        if (session?.Status != TrainingSessionStatus.Published)
        {
            return null;
        }

        // The days in the order they take place, so the reminder can say which one this is.
        var days = session.Occurrences.OrderBy(candidate => candidate.Schedule.StartsAt).ToList();
        var day = days.FindIndex(candidate => candidate.Id.Value == trainingOccurrenceId);

        if (day < 0)
        {
            return null;
        }

        return new OccurrenceReminderDto(
            days[day].Schedule.StartsAt,
            days[day].Schedule.EndsAt,
            day + 1,
            days.Count,
            enrollment.Seat.Name,
            SessionAccess.For(enrollment.Status.Name, enrollment.Seat.Name, SessionAccess.Of(session.Delivery)));
    }
}
