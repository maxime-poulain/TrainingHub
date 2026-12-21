using TrainingHub.Shared.Scheduling.Application.Dtos.Enrollments;

namespace TrainingHub.Shared.Scheduling.Application.Queries;

/// <summary>
/// Reads entitlement after cancellation, completion or refusal from Scheduling's committed facts.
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

    /// <summary>Reads the full refund a refusal owes, as the refused enrollment decides it (FIN-23).</summary>
    /// <param name="enrollmentId">The refused enrollment.</param>
    /// <param name="cancellationToken">A token to cancel the read.</param>
    /// <returns>
    /// The agreed price in euros including VAT, zero for a free session, or <see langword="null"/> when
    /// the enrollment is not refused or no longer exists.
    /// </returns>
    Task<decimal?> GetRefusalRefundDueAsync(Guid enrollmentId, CancellationToken cancellationToken = default);
}
