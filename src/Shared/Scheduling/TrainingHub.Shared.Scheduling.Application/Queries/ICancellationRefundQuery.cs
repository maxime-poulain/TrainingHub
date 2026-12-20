namespace TrainingHub.Shared.Scheduling.Application.Queries;

/// <summary>
/// Reads a page or a notice's cancellation entitlements from Scheduling's committed facts.
/// </summary>
public interface ICancellationRefundQuery
{
    /// <summary>Reads the full refund due for each canceled enrollment, when established.</summary>
    /// <param name="enrollmentIds">The enrollments in this read.</param>
    /// <param name="cancellationToken">A token to cancel the read.</param>
    /// <returns>Amounts in euros including VAT, by enrollment. An unknown amount stays null.</returns>
    Task<IReadOnlyDictionary<Guid, decimal?>> GetByEnrollmentIdsAsync(
        IReadOnlyCollection<Guid> enrollmentIds,
        CancellationToken cancellationToken = default);
}
