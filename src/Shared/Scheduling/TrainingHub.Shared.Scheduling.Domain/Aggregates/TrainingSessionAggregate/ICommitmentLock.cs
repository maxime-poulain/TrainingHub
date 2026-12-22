namespace TrainingHub.Shared.Scheduling.Domain.Aggregates.TrainingSessionAggregate;

/// <summary>
/// Serializes new commitments for one account or physical room.
/// Disposing without committing rolls back the change.
/// </summary>
public interface ICommitmentLock : IAsyncDisposable
{
    /// <summary>Commit an owned transaction. A nested lock lasts until the outer owner commits.</summary>
    Task CommitAsync(CancellationToken cancellationToken);
}
