using Microsoft.EntityFrameworkCore;
using TrainingHub.Shared.Scheduling.Application.Dtos.Enrollments;
using TrainingHub.Shared.Scheduling.Application.Projections;
using TrainingHub.Shared.Scheduling.Application.Queries;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.EnrollmentAggregate;
using TrainingHub.Shared.Scheduling.Infrastructure.ThirdParty.EfCore;

namespace TrainingHub.Shared.Scheduling.Infrastructure.Queries;

/// <inheritdoc />
/// <remarks>
/// Two reads, the enrollment then its session's delivery, narrowed by the one rule both stacks'
/// reads use. Nothing is tracked: this runs in the scope the delivery worker opened.
/// </remarks>
public sealed class EnrollmentAccessQuery(SchedulingDbContext schedulingDbContext, TimeProvider timeProvider) : IEnrollmentAccessQuery
{
    /// <inheritdoc />
    public async Task<SessionAccessDto?> GetByEnrollmentIdAsync(Guid enrollmentId, CancellationToken cancellationToken = default)
    {
        var id = EnrollmentId.Create(enrollmentId);

        var enrollment = await schedulingDbContext.Enrollments
            .AsNoTracking()
            .SingleOrDefaultAsync(candidate => candidate.Id == id, cancellationToken)
            .ConfigureAwait(false);

        if (enrollment is null)
        {
            return null;
        }

        var session = await schedulingDbContext.TrainingSessions
            .AsNoTracking()
            .SingleOrDefaultAsync(candidate => candidate.Id == enrollment.TrainingSessionId, cancellationToken)
            .ConfigureAwait(false);

        if (session is null)
        {
            return null;
        }

        // A pending date keeps the seat but cannot give directions to an obsolete appointment.
        var scheduled = session.Occurrences.Where(day => day.PostponedAt is null).ToList();
        if (!enrollment.Status.IsActiveAt(
                session.Status, scheduled.Max(day => (DateTimeOffset?)day.Schedule.EndsAt), timeProvider.GetUtcNow()))
        {
            return null;
        }

        // Every kind of seat held over the session's occurrences: both, for a participant who changed the
        // seat of some of them (ADR 0142).
        return SessionAccess.For(
            enrollment.Status.Name,
            enrollment.SeatsHeldOver(scheduled.Select(occurrence => occurrence.Id)),
            SessionAccess.Of(session.Delivery));
    }
}
