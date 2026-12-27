using TrainingHub.Shared.Scheduling.Application.Dtos.Enrollments;

namespace TrainingHub.Shared.Scheduling.Application.Queries;

/// <summary>
/// Reads entitlement after cancellation, completion or withdrawal from Scheduling's committed facts.
/// </summary>
public interface IEnrollmentRefundQuery
{
    /// <summary>Reads the refund decision for each selected enrollment.</summary>
    /// <param name="enrollmentIds">The enrollments in this read.</param>
    /// <param name="cancellationToken">A token to cancel the read.</param>
    /// <returns>Decisions by enrollment with established amounts in euros including VAT.</returns>
    Task<IReadOnlyDictionary<Guid, EnrollmentRefundDto>> GetByEnrollmentIdsAsync(
        IReadOnlyCollection<Guid> enrollmentIds,
        CancellationToken cancellationToken = default);

    /// <summary>Reads what a withdrawal settled, for the email that confirms it (ADR 0227).</summary>
    /// <param name="enrollmentId">The enrollment withdrawn.</param>
    /// <param name="cancellationToken">A token to cancel the read.</param>
    /// <returns>
    /// The full refund due, itself null when nothing is refunded; or <see langword="null"/> when there
    /// is nothing to say of one: the session was free, or another session's seat replaced this one.
    /// </returns>
    Task<EnrollmentRefundDto?> FindOnWithdrawalAsync(Guid enrollmentId, CancellationToken cancellationToken = default);
}
