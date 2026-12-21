namespace TrainingHub.Shared.Scheduling.Domain.Aggregates.TrainingSessionAggregate;

/// <summary>
/// Serializes new commitments for one account across attendance and teaching.
/// Disposing without committing rolls back the change.
/// </summary>
public interface ICommitmentLock : IAsyncDisposable
{
    /// <summary>Commit the unit of work's writes and release the account.</summary>
    Task CommitAsync(CancellationToken cancellationToken);
}
