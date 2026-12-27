using Microsoft.EntityFrameworkCore;
using TrainingHub.Shared.Scheduling.Application.Dtos.Enrollments;
using TrainingHub.Shared.Scheduling.Application.Queries;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.EnrollmentAggregate;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.EnrollmentAggregate.ValueObjects;
using TrainingHub.Shared.Scheduling.Infrastructure.ThirdParty.EfCore;
using TrainingHub.Shared.Scheduling.Infrastructure.ThirdParty.EfCore.Configurations;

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
                enrollment.AgreedPrice,
                enrollment.EnrolledAt,
                Declined = EF.Property<List<DeclinedOccurrence>>(enrollment, EnrollmentConfiguration.DeclinedOccurrencesField)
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
                session.CanceledOccurrences,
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
                session.CanceledOccurrences,
                Occurrences = session.Occurrences.ConvertAll(item => (item.Occurrence, item.Outcome))
            }, cancellationToken)
            .ConfigureAwait(false);

        foreach (var enrollment in enrollments)
        {
            if (sessions.TryGetValue(enrollment.TrainingSessionId, out var session))
            {
                var refundResult = enrollment.Status.RefundDue(
                    enrollment.AgreedPrice, enrollment.CanceledAt, session.Status, session.Cancellation, session.Occurrences,
                    LostTeaching.Since(enrollment.EnrolledAt, session.CanceledOccurrences, enrollment.Declined));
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
    public async Task<EnrollmentRefundDto?> FindOnWithdrawalAsync(Guid enrollmentId, CancellationToken cancellationToken = default)
    {
        var id = EnrollmentId.Create(enrollmentId);
        var withdrawn = await schedulingDbContext.Enrollments
            .AsNoTracking()
            .Where(enrollment => enrollment.Id == id && enrollment.Status == EnrollmentStatus.Withdrawn
                && enrollment.OutgoingTransferId == null)
            .Select(enrollment => new { enrollment.AgreedPrice, enrollment.WithdrawnWithRefund })
            .FirstOrDefaultAsync(cancellationToken)
            .ConfigureAwait(false);

        return withdrawn is null || withdrawn.AgreedPrice.IsFree
            ? null
            : new EnrollmentRefundDto(
                withdrawn.WithdrawnWithRefund ? withdrawn.AgreedPrice.AmountIncludingVat : null,
                PartialRefundDue: null,
                RefundPending: false);
    }
}
