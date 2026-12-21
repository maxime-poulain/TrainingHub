using Microsoft.EntityFrameworkCore;
using TrainingHub.Shared.Scheduling.Application.Dtos.Enrollments;
using TrainingHub.Shared.Scheduling.Application.Queries;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.EnrollmentAggregate;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.EnrollmentAggregate.ValueObjects;
using TrainingHub.Shared.Scheduling.Infrastructure.ThirdParty.EfCore;

namespace TrainingHub.Shared.Scheduling.Infrastructure.Queries;

/// <inheritdoc />
/// <remarks>
/// Read the agreed prices together, then each affected session once, even when notifying a whole
/// roster. The sheet contributes only its outcome. Neither marks nor entries are loaded.
/// </remarks>
public sealed class EnrollmentRefundQuery(SchedulingDbContext schedulingDbContext) : IEnrollmentRefundQuery
{
    /// <inheritdoc />
    public async Task<IReadOnlyDictionary<Guid, EnrollmentRefundDto>> GetByEnrollmentIdsAsync(
        IReadOnlyCollection<Guid> enrollmentIds,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(enrollmentIds);
        Dictionary<Guid, EnrollmentRefundDto> amounts = [];
        if (enrollmentIds.Count == 0)
        {
            return amounts;
        }

        var ids = enrollmentIds.Select(EnrollmentId.Create).ToList();
        var enrollments = await schedulingDbContext.Enrollments
            .AsNoTracking()
            .Where(enrollment => ids.Contains(enrollment.Id)
                && (enrollment.Status == EnrollmentStatus.Canceled || enrollment.Status == EnrollmentStatus.Confirmed))
            .Select(enrollment => new
            {
                enrollment.Id,
                enrollment.TrainingSessionId,
                enrollment.Status,
                enrollment.CanceledAt,
                enrollment.AgreedPrice
            })
            .ToListAsync(cancellationToken)
            .ConfigureAwait(false);

        var sessionIds = enrollments.Select(enrollment => enrollment.TrainingSessionId).Distinct().ToList();
        var sessions = await schedulingDbContext.TrainingSessions
            .AsNoTracking()
            .Where(session => sessionIds.Contains(session.Id))
            .Select(session => new
            {
                session.Id,
                session.Status,
                session.Cancellation,
                Occurrences = session.Occurrences.Select(occurrence => new
                {
                    Occurrence = occurrence,
                    Outcome = schedulingDbContext.AttendanceSheets
                        .Where(sheet => sheet.TrainingOccurrenceId == occurrence.Id)
                        .Select(sheet => sheet.Outcome)
                        .FirstOrDefault()
                }).ToList()
            })
            .ToDictionaryAsync(session => session.Id, session => new
            {
                session.Status,
                session.Cancellation,
                Occurrences = session.Occurrences.ConvertAll(item => (item.Occurrence, item.Outcome))
            }, cancellationToken)
            .ConfigureAwait(false);

        foreach (var enrollment in enrollments)
        {
            if (sessions.TryGetValue(enrollment.TrainingSessionId, out var session))
            {
                var refundResult = enrollment.Status.RefundDue(
                    enrollment.AgreedPrice, enrollment.CanceledAt, session.Status, session.Cancellation, session.Occurrences);
                amounts[enrollment.Id.Value] = refundResult.Match(
                    decision => new EnrollmentRefundDto(
                        decision.IsFull ? decision.AmountDue : null,
                        decision.IsFull ? null : decision.AmountDue,
                        decision.IsPending),
                    _ => throw new InvalidOperationException("The enrollment refund could not be determined."));
            }
        }

        return amounts;
    }

    /// <inheritdoc />
    /// <remarks>
    /// The enrollment is read whole, untracked, so that the refusal's entitlement stays the
    /// enrollment's own decision (<see cref="Enrollment.RefusalRefundDue"/>) rather than a copy here.
    /// </remarks>
    public async Task<decimal?> GetRefusalRefundDueAsync(Guid enrollmentId, CancellationToken cancellationToken = default)
    {
        var id = EnrollmentId.Create(enrollmentId);
        var enrollment = await schedulingDbContext.Enrollments
            .AsNoTracking()
            .FirstOrDefaultAsync(stored => stored.Id == id, cancellationToken)
            .ConfigureAwait(false);

        return enrollment?.RefusalRefundDue?.AmountIncludingVat;
    }
}
