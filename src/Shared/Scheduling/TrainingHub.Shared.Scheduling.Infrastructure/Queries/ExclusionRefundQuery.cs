using Microsoft.EntityFrameworkCore;
using TrainingHub.Shared.Scheduling.Application.Queries;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.EnrollmentAggregate;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.EnrollmentAggregate.ValueObjects;
using TrainingHub.Shared.Scheduling.Infrastructure.ThirdParty.EfCore;
using TrainingHub.Shared.Scheduling.Infrastructure.ThirdParty.EfCore.Configurations;

namespace TrainingHub.Shared.Scheduling.Infrastructure.Queries;

/// <summary>Read a single entitlement per effective exclusion using the latest available evidence.</summary>
public sealed class ExclusionRefundQuery(SchedulingDbContext context) : IExclusionRefundQuery
{
    /// <inheritdoc />
    public async Task<IReadOnlyDictionary<Guid, decimal?>> GetByEnrollmentIdsAsync(
        IReadOnlyCollection<Guid> enrollmentIds, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(enrollmentIds);
        var ids = enrollmentIds.Select(EnrollmentId.Create).ToList();
        Dictionary<Guid, decimal?> amounts = [];
        if (ids.Count == 0)
        {
            return amounts;
        }

        var enrollments = await context.Enrollments.AsNoTracking()
            .Where(item => ids.Contains(item.Id) && item.Status == EnrollmentStatus.Excluded)
            .Select(item => new
            {
                item.Id,
                item.TrainingSessionId,
                item.AgreedPrice,
                item.ExcludedAt,
                item.EnrolledAt,
                Declined = EF.Property<List<DeclinedOccurrence>>(item, EnrollmentConfiguration.DeclinedOccurrencesField)
            })
            .ToListAsync(cancellationToken)
            .ConfigureAwait(false);
        if (enrollments.Count == 0)
        {
            return amounts;
        }

        var sessionIds = enrollments.Select(item => item.TrainingSessionId).Distinct().ToList();
        var schedules = await context.TrainingSessions.AsNoTracking()
            .Where(session => sessionIds.Contains(session.Id))
            .Select(session => new
            {
                session.Id,
                session.CanceledOccurrences,
                Occurrences = session.Occurrences.Select(occurrence => new
                {
                    Occurrence = occurrence,
                    Outcome = context.AttendanceSheets.Where(sheet => sheet.TrainingOccurrenceId == occurrence.Id)
                        .Select(sheet => sheet.Outcome).FirstOrDefault()
                }).ToList()
            })
            .ToDictionaryAsync(session => session.Id,
                session => (Occurrences: session.Occurrences.ConvertAll(item => (item.Occurrence, item.Outcome)),
                    session.CanceledOccurrences), cancellationToken)
            .ConfigureAwait(false);

        foreach (var enrollment in enrollments)
        {
            if (!schedules.TryGetValue(enrollment.TrainingSessionId, out var session))
            {
                amounts[enrollment.Id.Value] = null;
                continue;
            }

            var refundResult = EnrollmentStatus.Excluded.RefundDueOnExclusion(
                enrollment.AgreedPrice, enrollment.ExcludedAt, session.Occurrences,
                LostTeaching.Since(enrollment.EnrolledAt, session.CanceledOccurrences, enrollment.Declined));
            amounts[enrollment.Id.Value] = refundResult.Match(
                amount => amount, _ => throw new InvalidOperationException("The exclusion refund could not be determined."));
        }

        return amounts;
    }
}
