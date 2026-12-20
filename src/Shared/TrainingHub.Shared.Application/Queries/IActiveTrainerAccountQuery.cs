namespace TrainingHub.Shared.Application.Queries;

/// <summary>Looks up the account of an active trainer without sharing the catalog model.</summary>
public interface IActiveTrainerAccountQuery
{
    /// <summary>No account is returned for a suspended or missing trainer.</summary>
    Task<Guid?> FindAsync(Guid trainerId, CancellationToken cancellationToken);
}
