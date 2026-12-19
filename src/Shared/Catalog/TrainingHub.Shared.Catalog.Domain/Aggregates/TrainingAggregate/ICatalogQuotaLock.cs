namespace TrainingHub.Shared.Catalog.Domain.Aggregates.TrainingAggregate;

/// <summary>
/// Holds the receiving trainer's quota stable against other additions until the change commits.
/// Disposing without committing abandons the change and releases the lock.
/// </summary>
public interface ICatalogQuotaLock : IAsyncDisposable
{
    /// <summary>Commits the writes made by the unit of work and releases the lock.</summary>
    Task CommitAsync(CancellationToken cancellationToken);
}
