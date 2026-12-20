using Microsoft.EntityFrameworkCore;
using TrainingHub.Shared.Scheduling.Application.Queries;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.EnrollmentAggregate;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.EnrollmentAggregate.Specifications;
using TrainingHub.Shared.Scheduling.Infrastructure.ThirdParty.EfCore;

namespace TrainingHub.Shared.Scheduling.Infrastructure.Queries;

/// <inheritdoc />
public sealed class NegativeRecordQuery(SchedulingDbContext context) : INegativeRecordQuery
{
    private static readonly NegativeRecordSpecification NegativeRecord = new();

    /// <inheritdoc />
    public async Task<int> CountAsync(Guid enrollmentId, Guid participantId, DateTimeOffset now, CancellationToken cancellationToken)
    {
        var id = EnrollmentId.Create(enrollmentId);
        var participant = UserId.Create(participantId);
        var enrollment = await context.Enrollments.AsNoTracking()
            .Where(item => item.Id == id && item.Participant == participant)
            .Select(item => new { item.TrainingSessionId, item.EnrolledAt })
            .SingleOrDefaultAsync(cancellationToken)
            .ConfigureAwait(false);
        if (enrollment is null)
        {
            return 0;
        }

        return await context.GetAssessmentsAsync(
                participant, now, (enrollment.TrainingSessionId, enrollment.EnrolledAt), cancellationToken)
            .CountAsync(NegativeRecord.IsSatisfiedBy, cancellationToken)
            .ConfigureAwait(false);
    }
}
