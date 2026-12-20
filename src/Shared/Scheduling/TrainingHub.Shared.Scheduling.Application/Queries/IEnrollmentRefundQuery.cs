using TrainingHub.Shared.Scheduling.Application.Dtos.Enrollments;

namespace TrainingHub.Shared.Scheduling.Application.Queries;

/// <summary>
/// Reads entitlement after cancellation or completion from Scheduling's committed facts.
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
}
