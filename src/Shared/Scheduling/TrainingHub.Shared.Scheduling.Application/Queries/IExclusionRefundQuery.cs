namespace TrainingHub.Shared.Scheduling.Application.Queries;

/// <summary>Read the current entitlement for each excluded participant on a page.</summary>
public interface IExclusionRefundQuery
{
    /// <summary>Amounts include VAT. Null means the delivery evidence is insufficient.</summary>
    Task<IReadOnlyDictionary<Guid, decimal?>> GetByEnrollmentIdsAsync(
        IReadOnlyCollection<Guid> enrollmentIds,
        CancellationToken cancellationToken = default);
}
