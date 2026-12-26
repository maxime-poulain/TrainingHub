using TrainingHub.Shared.Scheduling.Domain.Aggregates.AuthorSearchAggregate;
using TrainingHub.Shared.Scheduling.Infrastructure.ThirdParty.EfCore;

namespace TrainingHub.Shared.Scheduling.Infrastructure.Repositories;

/// <summary>
/// Stages the searches for the author of a removed comment through EF Core.
/// </summary>
public sealed class AuthorSearchRepository(SchedulingDbContext schedulingDbContext) : IAuthorSearchRepository
{
    /// <inheritdoc />
    public void Add(AuthorSearch search) => schedulingDbContext.AuthorSearches.Add(search);
}
