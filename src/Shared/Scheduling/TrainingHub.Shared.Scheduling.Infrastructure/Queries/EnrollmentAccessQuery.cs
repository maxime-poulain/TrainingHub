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
public sealed class EnrollmentAccessQuery(SchedulingDbContext schedulingDbContext) : IEnrollmentAccessQuery
{
    /// <inheritdoc />
    public async Task<SessionAccessDto?> GetByEnrollmentIdAsync(Guid enrollmentId, CancellationToken cancellationToken = default)
    {
        var id = EnrollmentId.Create(enrollmentId);

        var enrollment = await schedulingDbContext.Enrollments
            .AsNoTracking()
            .Where(candidate => candidate.Id == id)
            .Select(candidate => new { candidate.TrainingSessionId, candidate.Status, candidate.Seat })
            .SingleOrDefaultAsync(cancellationToken)
            .ConfigureAwait(false);

        if (enrollment is null)
        {
            return null;
        }

        var delivery = await schedulingDbContext.TrainingSessions
            .AsNoTracking()
            .Where(session => session.Id == enrollment.TrainingSessionId)
            .Select(session => session.Delivery)
            .SingleOrDefaultAsync(cancellationToken)
            .ConfigureAwait(false);

        return SessionAccess.For(enrollment.Status.Name, enrollment.Seat.Name, SessionAccess.Of(delivery));
    }
}
