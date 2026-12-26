namespace TrainingHub.Shared.Scheduling.Domain.Aggregates.AuthorSearchAggregate;

/// <summary>
/// Stages the searches for the author of a removed comment.
/// </summary>
/// <remarks>Staging only; the use case commits through <see cref="ISchedulingUnitOfWork"/>. A search is never changed.</remarks>
public interface IAuthorSearchRepository
{
    /// <summary>Stages a new search.</summary>
    /// <param name="search">The search.</param>
    void Add(AuthorSearch search);
}
